# ログインしていない本物の claude.ai のページで、読み込みの CPU を測る。
param([string]$Exe)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\common.ps1"
Write-Host "logical processors: $([Environment]::ProcessorCount)"
$first = $true
foreach ($x in 'none', 'noimg', 'noimg,cpu2', 'noimg,cpu1', 'none') {
  Launch $Exe $x '--remote-debugging-port=9222' -clean:$first; $first = $false
  1..3 | % { Measure-Refresh "real [$x] #$_"; Start-Sleep 2 }
  if ($x -eq 'none' -and -not $traced) { $traced = $true
    $t = Start-Process node -ArgumentList "$PSScriptRoot\trace.js" -PassThru -NoNewWindow; Start-Sleep 2
    Press $refresh; $t.WaitForExit(60000) | Out-Null
  }
  (LogText) -split "`n" | Select-Object -Last 2 | Write-Host
  Quit
}
