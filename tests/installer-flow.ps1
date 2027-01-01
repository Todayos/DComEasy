param([Parameter(Mandatory = $true)][string]$Setup)

$ErrorActionPreference = 'Stop'
$testRoot = Split-Path -Parent $Setup
$installDir = Join-Path $testRoot ('custom install ' + (-join @([char]0x901A, [char]0x4FE1)))
$registryKey = 'HKCU:\Software\DComEasyInstallerFlowTest'
if (-not (Test-Path $testRoot)) { throw "Test root is unavailable: $testRoot" }
if (Test-Path $registryKey) { throw "Refusing to modify existing test registration: $registryKey" }

$prompt = $null
$repairPrompt = $null
$uninstallProcess = $null
try {
    $nonemptyDir = Join-Path $testRoot 'nonempty'
    New-Item -ItemType Directory -Path $nonemptyDir | Out-Null
    Set-Content -Path (Join-Path $nonemptyDir 'keep.txt') -Value 'keep' -NoNewline
    $blocked = Start-Process -FilePath $Setup -ArgumentList '/S', "/D=$nonemptyDir" -Wait -PassThru
    if ($blocked.ExitCode -eq 0 -or (Test-Path (Join-Path $nonemptyDir 'DComEasy.exe')) -or (Test-Path $registryKey)) {
        throw 'Installer accepted a nonempty directory that could contain user-owned files'
    }

    $preexistingDesktop = Join-Path $testRoot 'DComEasy-desktop.lnk'
    $preexistingMenu = Join-Path $testRoot 'DComEasy.lnk'
    $foreignTarget = Join-Path $env:WINDIR 'notepad.exe'
    $collisionShell = New-Object -ComObject WScript.Shell
    foreach ($path in @($preexistingDesktop, $preexistingMenu)) {
        $foreignShortcut = $collisionShell.CreateShortcut($path)
        $foreignShortcut.TargetPath = $foreignTarget
        $foreignShortcut.Save()
    }
    $collisionDir = Join-Path $testRoot 'collision install'
    $collision = Start-Process -FilePath $Setup -ArgumentList '/S', "/D=$collisionDir" -Wait -PassThru
    $alternativeMenu = Join-Path $testRoot 'DComEasy (2).lnk'
    $alternativeDesktop = Join-Path $testRoot 'DComEasy-desktop (2).lnk'
    $collisionTarget = Join-Path $collisionDir 'DComEasy.exe'
    if ($collision.ExitCode -ne 0 -or -not (Test-Path $collisionTarget) -or
        -not (Test-Path $alternativeMenu) -or -not (Test-Path $alternativeDesktop) -or
        $collisionShell.CreateShortcut($preexistingDesktop).TargetPath -ne $foreignTarget -or
        $collisionShell.CreateShortcut($preexistingMenu).TargetPath -ne $foreignTarget -or
        $collisionShell.CreateShortcut($alternativeMenu).TargetPath -ne $collisionTarget -or
        $collisionShell.CreateShortcut($alternativeDesktop).TargetPath -ne $collisionTarget) {
        throw 'Same-name shortcuts blocked installation or were overwritten instead of using alternative names'
    }
    $collisionUninstall = Start-Process -FilePath (Join-Path $collisionDir 'Uninstall.exe') -ArgumentList '/S' -Wait -PassThru
    if ($collisionUninstall.ExitCode -ne 0 -or (Test-Path $alternativeMenu) -or (Test-Path $alternativeDesktop) -or
        -not (Test-Path $preexistingDesktop) -or -not (Test-Path $preexistingMenu) -or (Test-Path $registryKey)) {
        throw 'Collision-install uninstall did not remove only its own shortcuts'
    }
    Remove-Item -Path $preexistingDesktop
    Remove-Item -Path $preexistingMenu

    $first = Start-Process -FilePath $Setup -ArgumentList '/S', "/D=$installDir" -Wait -PassThru
    if ($first.ExitCode -ne 0) { throw "First install failed: $($first.ExitCode)" }
    $exe = Join-Path $installDir 'DComEasy.exe'
    if (-not (Test-Path $exe)) { throw "Custom install path was not used: $installDir" }
    if (-not (Test-Path (Join-Path $testRoot 'DComEasy.lnk'))) {
        throw 'Installer-owned shortcut was not created'
    }
    if (-not (Test-Path (Join-Path $testRoot 'DComEasy-desktop.lnk'))) {
        throw 'Desktop shortcut was not created'
    }
    $registeredPath = (Get-ItemProperty -Path $registryKey).InstallLocation
    if ($registeredPath -ne $installDir) { throw "Wrong InstallLocation: $registeredPath" }

    $uninstaller = Join-Path $installDir 'Uninstall.exe'
    Set-Content -Path $exe -Value 'damaged' -NoNewline
    Set-Content -Path (Join-Path $installDir 'user-note.txt') -Value 'keep' -NoNewline
    Remove-Item -Path $uninstaller
    Remove-Item -Path (Join-Path $testRoot 'DComEasy-desktop.lnk')
    $repaired = Start-Process -FilePath $Setup -ArgumentList '/S', "/D=$installDir" -Wait -PassThru
    if ($repaired.ExitCode -ne 0 -or -not (Test-Path $uninstaller) -or
        -not (Test-Path (Join-Path $testRoot 'DComEasy-desktop.lnk')) -or
        (Get-Content -Path $exe -Raw) -eq 'damaged' -or
        (Get-Content -Path (Join-Path $installDir 'user-note.txt') -Raw) -ne 'keep') {
        throw 'Missing-uninstaller registration was not repaired in place without deleting user files'
    }

    Remove-Item -Path $uninstaller
    Remove-ItemProperty -Path $registryKey -Name MenuShortcutPath,MenuShortcutFingerprint
    $legacyMenuPath = Join-Path $testRoot 'DComEasy.lnk'
    Remove-Item -Path $legacyMenuPath
    $legacyReplacement = $collisionShell.CreateShortcut($legacyMenuPath)
    $legacyReplacement.TargetPath = $foreignTarget
    $legacyReplacement.Save()
    $otherDir = Join-Path $testRoot 'another install'
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
    $repairPrompt = Start-Process -FilePath $Setup -PassThru
    $repairCondition = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::ProcessIdProperty, $repairPrompt.Id)
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class InstallerFlowNative {
    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hwnd, UInt32 message, IntPtr wparam, IntPtr lparam);
}
'@
    $nextCondition = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::AutomationIdProperty, '1')
    $noticeOkCondition = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::AutomationIdProperty, '2')
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    $noticeButton = $null
    do {
        foreach ($candidate in [Windows.Automation.AutomationElement]::RootElement.FindAll(
                [Windows.Automation.TreeScope]::Children, $repairCondition)) {
            $noticeText = @($candidate.Current.Name)
            foreach ($element in $candidate.FindAll([Windows.Automation.TreeScope]::Descendants,
                    [Windows.Automation.Condition]::TrueCondition)) {
                $noticeText += $element.Current.Name
            }
            if (($noticeText -join ' ') -like "*$installDir*") {
                $noticeButton = $candidate.FindFirst([Windows.Automation.TreeScope]::Descendants, $noticeOkCondition)
                if ($noticeButton) { break }
            }
        }
        if ($noticeButton) { break }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline -and -not $repairPrompt.HasExited)
    if (-not $noticeButton -or $noticeButton.Current.NativeWindowHandle -eq 0) {
        $windows = @()
        foreach ($candidate in [Windows.Automation.AutomationElement]::RootElement.FindAll(
                [Windows.Automation.TreeScope]::Children, $repairCondition)) {
            $children = @()
            foreach ($element in $candidate.FindAll([Windows.Automation.TreeScope]::Descendants,
                    [Windows.Automation.Condition]::TrueCondition)) {
                $children += "$($element.Current.AutomationId):$($element.Current.Name)"
            }
            $windows += "$($candidate.Current.Name)[$($children -join ' | ')]"
        }
        throw "Repair installer did not notify the user of the previous installation directory; windows=$($windows -join ' || ')"
    }
    [InstallerFlowNative]::SendMessage([IntPtr]$noticeButton.Current.NativeWindowHandle,
        0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    $nextButton = $null
    do {
        $repairWindow = [Windows.Automation.AutomationElement]::RootElement.FindFirst(
            [Windows.Automation.TreeScope]::Children, $repairCondition)
        if ($repairWindow) {
            $nextButton = $repairWindow.FindFirst([Windows.Automation.TreeScope]::Descendants, $nextCondition)
        }
        if ($nextButton -and $nextButton.Current.IsEnabled) { break }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline -and -not $repairPrompt.HasExited)
    if (-not $nextButton) { throw 'Repair installer did not show a welcome page' }
    if ($nextButton.Current.NativeWindowHandle -eq 0) { throw 'Repair welcome button has no native handle' }
    [InstallerFlowNative]::SendMessage([IntPtr]$nextButton.Current.NativeWindowHandle,
        0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    $directoryShown = $false
    do {
        $repairWindow = [Windows.Automation.AutomationElement]::RootElement.FindFirst(
            [Windows.Automation.TreeScope]::Children, $repairCondition)
        if ($repairWindow) {
            $directoryCondition = [Windows.Automation.PropertyCondition]::new(
                [Windows.Automation.AutomationElement]::AutomationIdProperty, '1019')
            $directoryField = $repairWindow.FindFirst([Windows.Automation.TreeScope]::Descendants, $directoryCondition)
            $directoryShown = $directoryField -and $directoryField.Current.Name -eq $installDir
        }
        if ($directoryShown) { break }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline -and -not $repairPrompt.HasExited)
    if (-not $directoryShown) {
        $controls = @()
        if ($repairWindow) {
            foreach ($element in $repairWindow.FindAll([Windows.Automation.TreeScope]::Descendants,
                    [Windows.Automation.Condition]::TrueCondition)) {
                $value = ''
                if ($element.Current.ControlType -eq [Windows.Automation.ControlType]::Edit) {
                    try { $value = $element.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value } catch {}
                }
                $controls += "$($element.Current.ControlType.ProgrammaticName):$($element.Current.AutomationId):$($element.Current.Name):$value"
            }
        }
        throw "Stale registration skipped the directory choice or did not preselect its old path; controls=$($controls -join ' | ')"
    }
    $spaceCondition = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::AutomationIdProperty, '1023')
    $spaceLabel = $repairWindow.FindFirst([Windows.Automation.TreeScope]::Descendants, $spaceCondition)
    if (-not $spaceLabel -or $spaceLabel.Current.Name -notmatch '5[.,]0 MB') {
        throw "Required space does not reflect the 4 MiB payload and 1 MiB installer overhead: $($spaceLabel.Current.Name)"
    }
    Stop-Process -Id $repairPrompt.Id -Force
    $repairPrompt.WaitForExit(30000) | Out-Null

    $restored = Start-Process -FilePath $Setup -ArgumentList '/S', "/D=$otherDir" -Wait -PassThru
    if ($restored.ExitCode -ne 0 -or
        -not (Test-Path (Join-Path $otherDir 'DComEasy.exe')) -or
        -not (Test-Path (Join-Path $otherDir 'Uninstall.exe')) -or
        (Get-ItemProperty -Path $registryKey).InstallLocation -ne $otherDir -or
        (Get-Content -Path (Join-Path $installDir 'user-note.txt') -Raw) -ne 'keep') {
        throw 'Stale registration did not move to the selected empty directory while preserving old files'
    }
    $relocatedShortcuts = New-Object -ComObject WScript.Shell
    if ($relocatedShortcuts.CreateShortcut($legacyMenuPath).TargetPath -ne $foreignTarget) {
        throw 'Relocation overwrote a foreign shortcut without ownership metadata'
    }
    foreach ($shortcutName in @('DComEasy (2).lnk', 'DComEasy-desktop.lnk')) {
        $target = $relocatedShortcuts.CreateShortcut((Join-Path $testRoot $shortcutName)).TargetPath
        if ($target -ne (Join-Path $otherDir 'DComEasy.exe')) {
            throw "Relocated shortcut still targets the old directory: $shortcutName -> $target"
        }
    }
    $installDir = $otherDir
    $exe = Join-Path $installDir 'DComEasy.exe'
    $uninstaller = Join-Path $installDir 'Uninstall.exe'
    $otherDir = Join-Path $testRoot 'third install'

    Set-Content -Path $exe -Value 'preserve' -NoNewline
    Set-Content -Path (Join-Path $installDir 'user-note.txt') -Value 'keep' -NoNewline
    $again = Start-Process -FilePath $Setup -ArgumentList '/S', "/D=$installDir" -Wait -PassThru
    if ($again.ExitCode -ne 0 -or (Get-Content -Path $exe -Raw) -eq 'preserve' -or
        (Get-Content -Path (Join-Path $installDir 'user-note.txt') -Raw) -ne 'keep' -or
        (Get-ItemProperty -Path $registryKey).InstallLocation -ne $installDir) {
        throw 'Second run did not upgrade the existing installation in place while preserving user files'
    }

    $previousInstallDir = $installDir
    $staleUninstaller = Join-Path $previousInstallDir 'uninstaller-copy.exe'
    Copy-Item -LiteralPath $uninstaller -Destination $staleUninstaller
    $previousUserFile = Join-Path $previousInstallDir 'user-note.txt'
    $differentPathAttempt = Start-Process -FilePath $Setup -ArgumentList '/S', "/D=$otherDir" -Wait -PassThru
    $relocatedExe = Join-Path $otherDir 'DComEasy.exe'
    if ($differentPathAttempt.ExitCode -ne 0 -or
        -not (Test-Path $relocatedExe) -or
        (Get-ItemProperty -Path $registryKey).InstallLocation -ne $otherDir -or
        (Get-Content -Path $previousUserFile -Raw) -ne 'keep') {
        throw 'Upgrade did not accept another empty directory while preserving the previous installation files'
    }
    $installDir = $otherDir
    $exe = $relocatedExe
    $uninstaller = Join-Path $installDir 'Uninstall.exe'

    if ((Test-Path (Join-Path $previousInstallDir 'Uninstall.exe')) -or
        -not (Test-Path (Join-Path $previousInstallDir 'Uninstall.exe.disabled'))) {
        throw 'Relocation left the old registered uninstaller active'
    }
    $staleAttempt = Start-Process -FilePath $staleUninstaller -ArgumentList '/S', "_?=$previousInstallDir" -Wait -PassThru
    if ($staleAttempt.ExitCode -eq 0 -or -not (Test-Path $exe) -or -not (Test-Path $uninstaller) -or
        -not (Test-Path (Join-Path $previousInstallDir 'DComEasy.exe')) -or
        (Get-ItemProperty -Path $registryKey).InstallLocation -ne $installDir) {
        throw 'An uninstaller outside the registered directory must refuse to uninstall'
    }

    $shortcutShell = New-Object -ComObject WScript.Shell
    foreach ($shortcutName in @('DComEasy (2).lnk', 'DComEasy-desktop.lnk')) {
        $target = $shortcutShell.CreateShortcut((Join-Path $testRoot $shortcutName)).TargetPath
        if ($target -ne $exe) { throw "Upgrade did not retarget the managed shortcut: $shortcutName -> $target" }
    }

    $upgradeUninstall = Start-Process -FilePath $uninstaller -ArgumentList '/S' -Wait -PassThru
    if ($upgradeUninstall.ExitCode -ne 0 -or (Test-Path $registryKey) -or (Test-Path $exe) -or
        (Test-Path (Join-Path $testRoot 'DComEasy (2).lnk')) -or
        (Test-Path (Join-Path $testRoot 'DComEasy-desktop.lnk')) -or
        $shortcutShell.CreateShortcut($legacyMenuPath).TargetPath -ne $foreignTarget -or
        -not (Test-Path $previousUserFile) -or
        -not (Test-Path (Join-Path $previousInstallDir 'DComEasy.exe'))) {
        throw 'Relocated upgrade did not uninstall cleanly while preserving the previous installation directory'
    }

    $freshDir = Join-Path $testRoot 'fresh install'
    $plainInstall = Start-Process -FilePath $Setup -ArgumentList '/S', "/D=$freshDir" -Wait -PassThru
    $desktopPath = Join-Path $testRoot 'DComEasy-desktop.lnk'
    if ($plainInstall.ExitCode -ne 0 -or -not (Test-Path $desktopPath) -or
        -not (Test-Path (Join-Path $testRoot 'DComEasy (2).lnk'))) {
        throw 'Fresh installation did not create its desktop shortcut'
    }
    $plainUninstall = Start-Process -FilePath (Join-Path $freshDir 'Uninstall.exe') -ArgumentList '/S' -Wait -PassThru
    if ($plainUninstall.ExitCode -ne 0 -or (Test-Path $desktopPath) -or
        (Test-Path (Join-Path $testRoot 'DComEasy (2).lnk')) -or
        $shortcutShell.CreateShortcut($legacyMenuPath).TargetPath -ne $foreignTarget) {
        throw 'Uninstaller did not remove its unchanged desktop shortcut'
    }
    Write-Output 'Installer flow tests passed'
}
finally {
    if ($uninstallProcess -and -not $uninstallProcess.HasExited) {
        Stop-Process -Id $uninstallProcess.Id -Force
    }
    if ($repairPrompt -and -not $repairPrompt.HasExited) { Stop-Process -Id $repairPrompt.Id -Force }
    if ($prompt -and -not $prompt.HasExited) { Stop-Process -Id $prompt.Id -Force }
    if (Test-Path $registryKey) { Remove-Item -Path $registryKey -Recurse -Force }
}
