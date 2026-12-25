# ログインしていない本物の claude.ai のページで、1 回の読み取りの中身を調べる。
param([string]$Exe)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\common.ps1"
Launch $Exe 'none' '--remote-debugging-port=9222' -clean
Measure-Refresh 'real warm-up'
Start-Sleep 2
$t = Start-Process node -ArgumentList "$PSScriptRoot\trace.js" -PassThru -NoNewWindow; Start-Sleep 2
Press $refresh; $t.WaitForExit(50000) | Out-Null
Quit
