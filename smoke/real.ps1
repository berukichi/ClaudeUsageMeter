# ログインしていない本物の claude.ai のページで、前の版と比べる。
param([string]$Old, [string]$New)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\common.ps1"
foreach ($exe in $Old, $New) {
  Launch $exe '' '--remote-debugging-port=9222' -clean
  1..3 | % { Measure-Refresh "real $(if ($exe -eq $Old) { 'before' } else { 'after' }) #$_"; Start-Sleep 1 }
  Quit
}
