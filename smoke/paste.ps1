# 利用者に渡す計測の貼り付けが PowerShell 5.1 で動き、それらしい数字になるか。
param([string]$Exe)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\common.ps1"
foreach ($x in 'none', 'early,cpu1') {
  Launch $Exe $x $fake -clean
  $h = $refresh; $job = [PowerShell]::Create().AddScript({ param($h) Start-Sleep 4; $h.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }).AddArgument($h); $null = $job.BeginInvoke()
  Write-Host "[$x]"; & "$PSScriptRoot\peak.ps1" | Out-String -Width 400 | Write-Host
  Write-Host "readings: $(Count $ok)"; Quit
}
