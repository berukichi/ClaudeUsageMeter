# 配布用の zip を作る(パッケージなし・.NET と Windows App SDK を同梱)。
#   powershell -ExecutionPolicy Bypass -File scripts\build-release.ps1            # x64
#   powershell -ExecutionPolicy Bypass -File scripts\build-release.ps1 -Arch arm64
# 出力: dist\ClaudeUsageMeter-win-<arch>.zip(展開して ClaudeUsageMeter.exe を開くだけで動く)
# ファイル名に版を入れないのは、サイトから「最新のリリースの zip」へ決まったアドレスでリンクするため。
param([ValidateSet('x64', 'arm64')][string]$Arch = 'x64')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'src\ClaudeUsageMeter\ClaudeUsageMeter.csproj'
$version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$platform = if ($Arch -eq 'arm64') { 'ARM64' } else { 'x64' }
$name = "ClaudeUsageMeter-win-$Arch"
$out = Join-Path $root "dist\$name\ClaudeUsageMeter"

Remove-Item (Join-Path $root "dist\$name") -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish $project -c Release -p:Platform=$platform -r "win-$Arch" -o $out
if ($LASTEXITCODE -ne 0) { throw "ビルドに失敗しました($LASTEXITCODE)" }

# 使わないデバッグ情報は入れない。
Get-ChildItem $out -Filter *.pdb -Recurse | Remove-Item -Force
Copy-Item (Join-Path $root 'README.md') $out

$zip = Join-Path $root "dist\$name.zip"
Remove-Item $zip -Force -ErrorAction SilentlyContinue
Compress-Archive -Path $out -DestinationPath $zip
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash
Write-Host "作成: $zip ($version)"
Write-Host "SHA-256: $hash"
