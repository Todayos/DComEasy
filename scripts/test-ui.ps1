param([string]$Configuration = "Release", [string]$ScreenshotDirectory = "")
$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "..\tests\DComEasy.App.UiTests\DComEasy.App.UiTests.csproj"
dotnet build $project -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$testArguments = @()
if ($ScreenshotDirectory) { $testArguments += $ScreenshotDirectory }
& (Join-Path $PSScriptRoot "..\tests\DComEasy.App.UiTests\bin\$Configuration\net10.0-windows\win-x86\DComEasy.App.UiTests.exe") @testArguments
exit $LASTEXITCODE
