# 値の読み取り・すぐの再更新・要ログイン・ログイン画面のあとの読み直しが動くか。
param([string]$Exe)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\common.ps1"
Add-Type -Namespace T -Name W -MemberDefinition '[DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);'
$fail = 0
function Check($pass, $m) { if ($pass) { Write-Host "PASS $m" } else { Write-Host "FAIL $m"; $script:fail++ } }
function Pages { @((Invoke-RestMethod http://127.0.0.1:9222/json/list) | ? { $_.type -in 'page', 'webview' } | % { $_.url }) }
function Masks { (Get-Process msedgewebview2 | % { try { '{0:X}' -f [long]$_.ProcessorAffinity } catch { '?' } } | Group-Object | % { "$($_.Name)x$($_.Count)" }) -join ' ' }
function Last { ((LogText) -split "`n" | ? { $_ -match $ended } | Select-Object -Last 1).Trim() }
function Go($what, $label, $max = 40) { $n = Count $what; $sw = [Diagnostics.Stopwatch]::StartNew(); Press $refresh; Check (WaitCount $what ($n + 1) $max) ("{0} ({1:0.0} s) {2}" -f $label, $sw.Elapsed.TotalSeconds, (Last)) }
Launch $Exe '' $fake -clean

Check ((Count $ok) -eq 1) "first read: $(Last)"
Write-Host "affinity while waiting: $(Masks)"
Check (@(Pages | ? { $_ -ne 'about:blank' }).Count -eq 0) 'blank while waiting'
foreach ($delay in 0, 0, 0, 10, 60, 200) { $n = Count $ok; Go $ok 'read'; if ($delay) { Start-Sleep -Milliseconds $delay }; Go $ok "read $delay ms after the previous one" }
$credit = (LogText) -split "`n" | ? { $_ -match $ok }; Check (@($credit | ? { $_ -notmatch 'credit-json' }).Count -eq 0) 'every read has both usage and credit'
Server '/mode?nocredit' | Out-Null; Go $ok 'credit disappears'; Check ((Last) -notmatch 'credit') 'credit is gone'
Server '/mode?ok' | Out-Null; Go $ok 'credit comes back'; Check ((Last) -match 'credit') 'credit is back'
Check ((Count $bad) -eq 0) 'no failures in the log'
Server '/mode?login' | Out-Null; Go $needs 'needs login' 60
$null = FindIn $w 'Sign-in needed'; Start-Sleep 1
Check (@(Pages | ? { $_ -ne 'about:blank' }).Count -eq 0) 'login page is not left running'
Press (FindIn $w 'Sign in...'); $l = WaitWin 'Sign in to Claude'
for ($i = 0; $i -lt 60 -and -not (@(Pages) -match '/login'); $i++) { Start-Sleep -Milliseconds 500 }
Check ([bool](@(Pages) -match '/login')) 'sign-in window opens the page'
Write-Host "affinity while signing in: $(Masks)"
Server '/mode?ok' | Out-Null; $n = Count $ok
[T.W]::PostMessageW([IntPtr]$l.Current.NativeWindowHandle, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
Check (WaitCount $ok ($n + 1) 60) "reads again after the sign-in window closes: $(Last)"
Start-Sleep 2; Write-Host "affinity after signing in: $(Masks)"
Check (@(Pages | ? { $_ -ne 'about:blank' }).Count -eq 0) 'no page is left running'
1..3 | % { $b = (Server '/counts').beat; & "$PSScriptRoot\measure.ps1" | Out-String -Width 200 | Write-Host; Write-Host "waiting, 10 s window #$_, requests from the page: $((Server '/counts').beat - $b)" }
Go $ok 'one more read'; Start-Sleep 1
1..3 | % { & "$PSScriptRoot\measure.ps1" | Out-String -Width 200 | Write-Host }
Check (-not $app.HasExited) 'app is still running'
Write-Host (LogText); Quit
Write-Host "failures: $fail"; exit [int]($fail -gt 0)
