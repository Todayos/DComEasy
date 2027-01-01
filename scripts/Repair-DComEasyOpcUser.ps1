# Repair password expiry on a local OPC account created by an earlier DComEasy release.
# Run elevated. Omit -Apply to inspect the account without changing it.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string] $UserName,

    [switch] $Apply
)

$ErrorActionPreference = 'Stop'

$account = Get-LocalUser -Name $UserName -ErrorAction Stop
$managedDescriptions = @(
    'DComEasy 创建的 OPC DCOM 本地用户',
    'OPC DCOM local user created by DComEasy'
)
if ($account.Description -notin $managedDescriptions) {
    throw "账户 '$UserName' 没有 DComEasy 创建标记；未修改账户。"
}

$originalSid = $account.SID.Value
$originalPasswordLastSet = $account.PasswordLastSet

if ($Apply) {
    Set-LocalUser -Name $account.Name -PasswordNeverExpires $true -ErrorAction Stop
}

$after = Get-LocalUser -Name $account.Name -ErrorAction Stop
if ($after.SID.Value -ne $originalSid -or $after.PasswordLastSet -ne $originalPasswordLastSet) {
    throw '账户 SID 或密码修改时间发生变化；请在 Windows 用户管理中检查账户。'
}

$adsi = [ADSI]"WinNT://$env:COMPUTERNAME/$($after.Name),user"
$passwordExpired = [int] $adsi.PasswordExpired.Value
$neverExpires = (([int] $adsi.UserFlags.Value) -band 0x10000) -ne 0

if ($Apply -and ($after.PasswordExpires -or $passwordExpired -ne 0 -or -not $neverExpires)) {
    throw '修复后账户仍显示密码到期；请在 Windows 用户管理中检查账户。'
}

[pscustomobject]@{
    UserName = $after.Name
    SID = $after.SID.Value
    PasswordLastSet = $after.PasswordLastSet
    PasswordExpires = $after.PasswordExpires
    PasswordExpired = $passwordExpired
    PasswordNeverExpires = $neverExpires
    Status = if ($Apply) { '已修复并复查' } else { '仅检查，未修改' }
}
