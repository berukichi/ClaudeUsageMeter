[Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
if (-not ('Sampler' -as [type])) { Add-Type -Path "$PSScriptRoot\Sampler.cs" -ReferencedAssemblies System.Management, System.Core, System }
$A = [Windows.Automation.AutomationElement]; $S = [Windows.Automation.TreeScope]
$data = "$env:LOCALAPPDATA\ClaudeUsageMeter"; $log = "$data\logs\app.log"
$key = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge\WebView2\AdditionalBrowserArguments'
function LogText { if (Test-Path $log) { $f = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite,Delete'); try { (New-Object IO.StreamReader($f, [Text.Encoding]::UTF8)).ReadToEnd() } finally { $f.Close() } } else { '' } }
function Count($what) { [regex]::Matches((LogText), $what).Count }
function WaitCount($what, $n, $sec) { $sw = [Diagnostics.Stopwatch]::StartNew(); while ($sw.Elapsed.TotalSeconds -lt $sec) { if ((Count $what) -ge $n) { return $true }; Start-Sleep -Milliseconds 30 }; $false }
function Win($name) { $A::RootElement.FindFirst($S::Children, (New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name))) }
function WaitWin($name) { for ($i = 0; $i -lt 100; $i++) { $w = Win $name; if ($w) { return $w }; Start-Sleep -Milliseconds 200 }; throw "window not found: $name" }
function FindIn($w, $name) { for ($i = 0; $i -lt 50; $i++) { $e = $w.FindFirst($S::Descendants, (New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name))); if ($e) { return $e }; Start-Sleep -Milliseconds 200 }; throw "element not found: $name" }
function Press($e) { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
$ended = '読み取りました|ログインが必要です|読み取れませんでした|読み取りに失敗'
function Launch($exe, $x, $browserArgs, [switch]$clean) {
  if ($clean) { Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue }
  New-Item "$data\logs" -ItemType Directory -Force | Out-Null
  Remove-Item $log -ErrorAction SilentlyContinue
  '{ "Welcomed": true, "RefreshMinutes": 30 }' | Set-Content "$data\settings.json" -Encoding ASCII
  New-Item $key -Force | Out-Null; Set-ItemProperty $key 'ClaudeUsageMeter.exe' $browserArgs
  $env:METER_X = $x
  $script:app = Start-Process $exe -PassThru
  if (-not (WaitCount $ended 1 60)) { Write-Host "NO FIRST READ: $(LogText)" }
  Start-Process $exe | Out-Null
  $script:w = WaitWin 'Claude Usage Meter settings'
  $script:refresh = FindIn $w 'Refresh now'
  Start-Sleep 3
}
$fake = '--host-resolver-rules="MAP claude.ai:443 127.0.0.1:8443" --ignore-certificate-errors --remote-debugging-port=9222'
$ok = '読み取りました'; $needs = 'ログインが必要です'; $bad = '読み取れませんでした|読み取りに失敗|未処理の例外|ページを空にできません|できません'
function Server($path) { & curl.exe -sk --noproxy '*' "https://127.0.0.1:8443$path" | ConvertFrom-Json }
function Quit { Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue; Start-Sleep 3; Stop-Process -Name msedgewebview2 -Force -ErrorAction SilentlyContinue; Start-Sleep 1 }
function Measure-Refresh($label) {
  $n = Count $ended; $m = New-Object Sampler; $m.Start(); $sw = [Diagnostics.Stopwatch]::StartNew()
  Press $refresh; $ok = WaitCount $ended ($n + 1) 60; $sec = $sw.Elapsed.TotalSeconds
  Start-Sleep -Milliseconds 1500
  Write-Host ("{0}: {1:0.0} s, {2}" -f $label, $sec, $m.Stop())
}
