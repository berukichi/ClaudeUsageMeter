& {
  $n = [Environment]::ProcessorCount; $names = 'msedgewebview2', 'ClaudeUsageMeter'
  $last = @{}; $sec = New-Object 'double[]' 25
  Get-Process $names -ErrorAction SilentlyContinue | % { $last[$_.Id] = $_.CPU }
  Write-Host 'タスクバーのメーターを今クリックしてください(25 秒測ります)'
  $sw = [Diagnostics.Stopwatch]::StartNew()
  while (($t = $sw.Elapsed.TotalSeconds) -lt 25) {
    Get-Process $names -ErrorAction SilentlyContinue | % {
      $sec[[int][math]::Floor($t)] += [math]::Max(0, $_.CPU - [double]$last[$_.Id]); $last[$_.Id] = $_.CPU
    }
    Start-Sleep -Milliseconds 100
  }
  '1 秒ごとの使用率(%): ' + (($sec | % { '{0:N1}' -f ($_ / $n * 100) }) -join ' ')
  '最大: {0:N1} %  CPU 時間の合計: {1:N1} 秒' -f (($sec | Measure-Object -Maximum).Maximum / $n * 100), ($sec | Measure-Object -Sum).Sum
}
