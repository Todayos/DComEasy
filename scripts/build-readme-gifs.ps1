[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$ffmpeg = (Get-Command ffmpeg.exe).Source
dotnet build (Join-Path $repo 'tests\DComEasy.App.UiTests') -c Debug --nologo
if ($LASTEXITCODE -ne 0) { throw 'UI test build failed' }

# Only the test application uses the simulated server. No desktop recording.
$frames = Join-Path ([IO.Path]::GetTempPath()) ('DComEasy-demo-' + [guid]::NewGuid().ToString('N'))
$timeline = [ordered]@{ diagnosis=3; configuration=2; templates=2; connection=2; 'single-read'=1; 'batch-refresh-5s'=2; 'monitoring-tasks'=2 }
20..39 | ForEach-Object { $timeline["trend-$_"] = '0.20' }
$timeline['trend-40'] = 2
$timeline['samples'] = 3
$filter = 'scale=1080:-2:flags=lanczos,split[a][b];[a]palettegen=stats_mode=full[p];[b][p]paletteuse=dither=none'
foreach ($lang in 'en-US','zh-CN') {
    & (Join-Path $PSScriptRoot 'test-monitoring-isolated.ps1') -OnlyCheck release-screenshots -ScreenshotDirectory $frames -ScreenshotLanguage $lang
    if ($LASTEXITCODE -ne 0) { throw "Capture failed: $lang" }
    $list = Join-Path $frames "$lang.txt"
    $lines = foreach ($scene in $timeline.Keys) {
        "file '$scene-$lang.png'"
        "duration $($timeline[$scene])"
    }
    Set-Content -LiteralPath $list -Value $lines -Encoding ascii
    $gif = Join-Path $frames "quick-start-$lang.gif"
    & $ffmpeg -loglevel error -y -f concat -i $list -filter_complex $filter -fps_mode vfr -loop 0 -final_delay 300 $gif
    if ($LASTEXITCODE -ne 0) { throw "GIF encoding failed: $lang" }
    Copy-Item -LiteralPath $gif -Destination (Join-Path $repo "docs\assets\readme\quick-start-$lang.gif") -Force
}
Write-Host "Captures: $frames"
