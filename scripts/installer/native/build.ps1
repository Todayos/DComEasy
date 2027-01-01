param([switch]$Test)
$ErrorActionPreference = 'Stop'
$buildRoot = Join-Path ([IO.Path]::GetTempPath()) 'DComEasy.InstallerDialogs'
$marker = Join-Path $buildRoot '.agent-owned'
if ((Test-Path -LiteralPath $buildRoot) -and -not (Test-Path -LiteralPath $marker)) {
    throw "Refusing to use an unowned build directory: $buildRoot"
}
New-Item -ItemType Directory -Path $buildRoot -Force | Out-Null
New-Item -ItemType File -Path $marker -Force | Out-Null
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$installation = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $installation) { throw 'MSVC x86 desktop C++ tools are required to rebuild the helper.' }
$developerCommand = Join-Path $installation 'Common7\Tools\VsDevCmd.bat'
# Import only the toolchain environment into this process. Preserve TEMP/TMP.
Push-Location $buildRoot
try {
    $toolEnvironment = & $env:ComSpec /d /c "call `"$developerCommand`" -no_logo -arch=x86 -host_arch=x64 >nul && set"
    if ($LASTEXITCODE -ne 0) { throw 'Unable to initialize the MSVC toolchain.' }
}
finally { Pop-Location }
foreach ($line in $toolEnvironment) {
    if ($line -match '^([^=]+)=(.*)$' -and $Matches[1] -notin @('TEMP', 'TMP')) {
        [Environment]::SetEnvironmentVariable($Matches[1], $Matches[2], 'Process')
    }
}
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).ProviderPath
Push-Location $buildRoot
try {
    $common = @('/nologo', '/W4', '/WX', '/O2', '/MT', '/EHsc', '/utf-8', '/std:c++17',
        '/DUNICODE', '/D_UNICODE', '/D_WIN32_WINNT=0x0601', '/Brepro')
    & cl.exe @common /LD (Join-Path $PSScriptRoot 'Dialog.cpp') /Fe:DComEasyDialogs.dll /link `
        user32.lib gdi32.lib comctl32.lib "/DEF:$(Join-Path $PSScriptRoot 'Dialog.def')" /MACHINE:X86 /Brepro
    if ($LASTEXITCODE -ne 0) { throw "Native dialog compilation failed: $LASTEXITCODE" }
    if ($Test) {
        & cl.exe @common (Join-Path $repository 'tests\installer-dialog-native.cpp') `
            /Fe:dialog-tests.exe /link user32.lib gdi32.lib comctl32.lib /MACHINE:X86 /Brepro
        if ($LASTEXITCODE -ne 0) { throw "Native dialog test compilation failed: $LASTEXITCODE" }
        foreach ($font in @('ReportSans.ttf', 'ReportSans-Bold.ttf')) {
            Copy-Item -LiteralPath (Join-Path $repository "src\DComEasy.App\Assets\Reports\$font") -Destination $buildRoot
        }
        & '.\dialog-tests.exe' $buildRoot
        if ($LASTEXITCODE -ne 0) { throw "Native dialog tests failed: $LASTEXITCODE" }
        Add-Type -AssemblyName System.Drawing
        foreach ($name in @('confirmation', 'error')) {
            $image = [System.Drawing.Bitmap]::FromFile((Join-Path $buildRoot "$name.bmp"))
            try { $image.Save((Join-Path $buildRoot "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png) }
            finally { $image.Dispose() }
        }
    }
    Copy-Item -LiteralPath (Join-Path $buildRoot 'DComEasyDialogs.dll') -Destination $PSScriptRoot -Force
    & dumpbin.exe /nologo /dependents (Join-Path $PSScriptRoot 'DComEasyDialogs.dll')
    if ($LASTEXITCODE -ne 0) { throw 'Unable to inspect DLL dependencies.' }
}
finally {
    Pop-Location
    # Only known build outputs are removed; the fixed owned directory is reused.
    foreach ($name in @('Dialog.obj', 'DComEasyDialogs.dll', 'DComEasyDialogs.lib', 'DComEasyDialogs.exp',
        'installer-dialog-native.obj', 'dialog-tests.exe', 'ReportSans.ttf', 'ReportSans-Bold.ttf',
        'confirmation.bmp', 'error.bmp')) {
        $artifact = Join-Path $buildRoot $name
        if (Test-Path -LiteralPath $artifact) { Remove-Item -LiteralPath $artifact }
    }
}
