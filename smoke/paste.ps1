# 利用者に渡す計測の貼り付けが PowerShell 5.1 で動き、それらしい数字になるか。
param([string]$Old, [string]$New)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\common.ps1"
foreach ($exe in $Old, $New) {
  Launch $exe '' $fake -clean
  $ps = [PowerShell]::Create().AddScript({ param($h, $p) Start-Sleep 4; $h.GetCurrentPattern($p).Invoke() }).AddArgument($refresh).AddArgument([Windows.Automation.InvokePattern]::Pattern); $null = $ps.BeginInvoke()
  Write-Host "[$exe]"; & "$PSScriptRoot\peak.ps1" | Out-String -Width 400 | Write-Host
  Write-Host "readings: $(Count $ok) $($ps.Streams.Error)"; Quit
}
