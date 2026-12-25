# 重い代わりのページで、1 回の読み取りの CPU を比べる。
param([string]$Exe, [string]$Label, [string]$X)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\common.ps1"
Launch $Exe $X $fake -clean
$n = Count $ok
1..4 | % { Measure-Refresh "$Label #$_"; Start-Sleep 1 }
Write-Host "$Label readings ok: $((Count $ok) - $n) of 4, failures: $(Count $bad)"
Write-Host ("$Label " + (Server '/counts' | ConvertTo-Json -Compress))
Write-Host (((LogText) -split "`n" | ? { $_ -match 'CPU|失敗|できません' }) -join "`n")
Quit
