& {
  $n = [Environment]::ProcessorCount; $a = @{}; $b = @{}; $p = @{}
  $names = 'msedgewebview2', 'ClaudeUsageMeter'
  $sw = [Diagnostics.Stopwatch]::StartNew()
  Get-Process $names -ErrorAction SilentlyContinue | % { $a[$_.Id] = $_.CPU }
  Start-Sleep 10
  Get-Process $names -ErrorAction SilentlyContinue | % { $b[$_.Id] = $_.CPU }
  $t = $sw.Elapsed.TotalSeconds
  Get-CimInstance Win32_Process | % { $p[[int]$_.ProcessId] = $_ }
  $r = foreach ($id in @($b.Keys)) {
    if (-not $a.ContainsKey($id)) { continue }
    $c = $p[$id]; $q = $c
    while ($q.Name -eq 'msedgewebview2.exe') { $q = $p[[int]$q.ParentProcessId] }
    $type = [regex]::Match("$($c.CommandLine)", '--type=(\S+)').Groups[1].Value
    $cpu = [math]::Round(($b[$id] - $a[$id]) / $t / $n * 100, 2)
    New-Object PSObject -Property @{ CPU = $cpu; ProcId = $id; App = $q.Name; Process = $c.Name; Type = $type }
  }
  $r | Sort-Object CPU -Descending | Format-Table CPU, App, Process, Type, ProcId -AutoSize
  $r | Group-Object App | % { '{0}: {1:N2} %' -f $_.Name, ($_.Group | Measure-Object CPU -Sum).Sum }
}
