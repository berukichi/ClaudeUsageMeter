param([string]$Label, [string]$Exe)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -Namespace T -Name W -MemberDefinition '[DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);'
$A = [Windows.Automation.AutomationElement]; $S = [Windows.Automation.TreeScope]
$data = "$env:LOCALAPPDATA\ClaudeUsageMeter"; $log = "$data\logs\app.log"
$fail = 0
function Say($m) { Write-Host ("[{0}] {1:HH:mm:ss.fff} {2}" -f $Label, (Get-Date), $m) }
function Check($ok, $m) { if ($ok) { Say "PASS $m" } else { Say "FAIL $m"; $script:fail++ } }
function LogText { if (Test-Path $log) { $f = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite,Delete'); try { (New-Object IO.StreamReader($f, [Text.Encoding]::UTF8)).ReadToEnd() } finally { $f.Close() } } else { '' } }
function Count($what) { [regex]::Matches((LogText), $what).Count }
function WaitCount($what, $n, $sec) { $sw = [Diagnostics.Stopwatch]::StartNew(); while ($sw.Elapsed.TotalSeconds -lt $sec) { if ((Count $what) -ge $n) { return $true }; Start-Sleep -Milliseconds 5 }; $false }
function Pages { @((Invoke-RestMethod http://127.0.0.1:9222/json/list) | ? { $_.type -in 'page', 'webview' } | % { $_.url }) }
function Server($path) { & curl.exe -sk --noproxy '*' "https://127.0.0.1:8443$path" | ConvertFrom-Json }
function Win($name) { $A::RootElement.FindFirst($S::Children, (New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name))) }
function WaitWin($name) { for ($i = 0; $i -lt 100; $i++) { $w = Win $name; if ($w) { return $w }; Start-Sleep -Milliseconds 200 }; throw "window not found: $name" }
function FindIn($w, $name) { for ($i = 0; $i -lt 50; $i++) { $e = $w.FindFirst($S::Descendants, (New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name))); if ($e) { return $e }; Start-Sleep -Milliseconds 200 }; throw "element not found: $name" }
function Press($e) { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
$ok = '読み取りました'; $needs = 'ログインが必要です'; $bad = '読み取れませんでした|読み取りに失敗|未処理の例外|ページを空にできません|受け取りに失敗'

Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue
New-Item $data -ItemType Directory | Out-Null
'{ "Welcomed": true, "RefreshMinutes": 30 }' | Set-Content "$data\settings.json" -Encoding ASCII
# 管理者で動く試験機では環境変数の指定が無視されるので、ポリシーで渡す。
$key = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge\WebView2\AdditionalBrowserArguments'
New-Item $key -Force | Out-Null
Set-ItemProperty $key 'ClaudeUsageMeter.exe' '--host-resolver-rules="MAP claude.ai:443 127.0.0.1:8443" --ignore-certificate-errors --remote-debugging-port=9222'
Server '/mode?ok' | Out-Null
$app = Start-Process $Exe -PassThru
$first = WaitCount $ok 1 45
Check $first 'first read after launch'
if (-not $first) {
  Say "app exited: $($app.HasExited)"; Say 'app.log:'; Write-Host (LogText)
  Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe' or Name='ClaudeUsageMeter.exe' or Name='explorer.exe'" | % { "$($_.ProcessId) $($_.Name) $($_.CommandLine)" } | Write-Host
  Get-ChildItem 'C:\Program Files (x86)\Microsoft\EdgeWebView\Application' -ErrorAction SilentlyContinue | % Name | Write-Host
  Server '/counts' | Out-String | Write-Host
  netstat -ano | Select-String 'LISTENING' | Select-String '127.0.0.1' | Out-String | Write-Host
}
Start-Sleep 3
$pages = Pages; Say "pages while waiting: $($pages -join ' , ')"
$b1 = (Server '/counts').beat
& "$PSScriptRoot\measure.ps1" | Out-String -Width 200 | Write-Host
$b2 = (Server '/counts').beat
Say "requests from the page during the measurement: $($b2 - $b1)"
if ($Label -eq 'new') { Check (@($pages | ? { $_ -ne 'about:blank' }).Count -eq 0) 'page is blank while waiting'; Check ($b2 -eq $b1) 'page does nothing while waiting' }

Start-Process $Exe | Out-Null   # 2 つ目の起動 = 設定画面を開く
$w = WaitWin 'Claude Usage Meter settings'
$refresh = FindIn $w 'Refresh now'
foreach ($delay in 0, 0, 0, 10, 30, 60, 120, 300) {
  $n = Count $ok; $u = (Server '/counts').usage
  Press $refresh
  Check (WaitCount $ok ($n + 1) 40) 'read finishes'
  if ($delay) { Start-Sleep -Milliseconds $delay }
  $sw = [Diagnostics.Stopwatch]::StartNew()
  Press $refresh
  $done = WaitCount $ok ($n + 2) 40
  Check $done ("refresh {0} ms after the previous read ({1:N1} s, page opened {2} times)" -f $delay, $sw.Elapsed.TotalSeconds, ((Server '/counts').usage - $u))
  Start-Sleep 1
}
Start-Sleep 2
Check ((Count $bad) -eq 0) 'no failures in the log'

Server '/mode?login' | Out-Null
Press $refresh
Check (WaitCount $needs 1 60) 'needs-login state'
Start-Sleep 2
$null = FindIn $w 'Sign-in needed'; Say 'PASS settings window shows Sign-in needed'
$pages = Pages; Say "pages after needs-login: $($pages -join ' , ')"
if ($Label -eq 'new') { Check (@($pages | ? { $_ -ne 'about:blank' }).Count -eq 0) 'login page is not left running' }

Press (FindIn $w 'Sign in...')
$l = WaitWin 'Sign in to Claude'
for ($i = 0; $i -lt 60 -and -not (@(Pages) -match '/login'); $i++) { Start-Sleep -Milliseconds 500 }
Check ([bool](@(Pages) -match '/login')) "sign-in window opens the page: $((Pages) -join ' , ')"
Server '/mode?ok' | Out-Null
$n = Count $ok
[T.W]::PostMessageW([IntPtr]$l.Current.NativeWindowHandle, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
Check (WaitCount $ok ($n + 1) 60) 'reads again after the sign-in window closes'
Start-Sleep 5
$pages = Pages; Say "pages after the sign-in window closed: $($pages -join ' , ')"
$b1 = (Server '/counts').beat
& "$PSScriptRoot\measure.ps1" | Out-String -Width 200 | Write-Host
Say "requests from pages during the measurement: $((Server '/counts').beat - $b1)"
if ($Label -eq 'new') { Check (@($pages | ? { $_ -ne 'about:blank' }).Count -eq 0) 'no page is left running after signing in' }
Check (-not $app.HasExited) 'app is still running'
Say 'app.log:'; Write-Host (LogText)
Stop-Process -Id $app.Id -Force
Start-Sleep 5
Say "failures: $fail"
if ($Label -eq 'new' -and $fail) { exit 1 }
exit 0
