$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot '..\scripts\publish-win-x86.ps1'

function Assert-FailureContains([string]$Expected, [scriptblock]$Action) {
    try {
        & $Action
        throw "Expected publish to reject arguments: $Expected"
    }
    catch {
        if ($_.Exception.Message -notlike "*$Expected*") { throw }
    }
}


Assert-FailureContains 'UnexpectedArgument' { & $script -UnexpectedArgument }

Write-Host 'Publish PowerShell argument tests passed'
