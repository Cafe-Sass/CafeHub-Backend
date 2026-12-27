# CafeHub E2E runner (Windows PowerShell 5.1). LOCAL B ONLY. Never prints passwords.
#   .\run_e2e.ps1               reset B to Golden, then run everything once
#   .\run_e2e.ps1 -Repeat 3     three runs in a row, each on a fresh reset
param(
  [int]$Repeat = 1,
  [string]$Only = '',
  [string]$ResetScript = "$env:USERPROFILE\Downloads\run_regression.ps1"
)

$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$env:FORCE_COLOR = '0'
$api = 'http://localhost:5089'
$rep = 'C:\Users\basmf\cafehub_reports'
$out = "$rep\e2e_" + (Get-Date -Format 'yyyyMMdd_HHmmss')

if (-not (Test-Path $ResetScript)) { Write-Host "STOP: reset script not found: $ResetScript"; return }
New-Item -ItemType Directory -Force $out | Out-Null

$f = Get-ChildItem -Path "$env:USERPROFILE\Downloads","$env:USERPROFILE\Documents","$env:USERPROFILE\Desktop" -Recurse -Filter 'CAFEHUB_SECRETS_LOCAL_ONLY*.md' -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $f) { Write-Host 'STOP: secrets file not found'; return }
$t = Get-Content $f.FullName -Raw -Encoding UTF8
$env:DEMOPW  = [regex]::Match($t, 'generator_demo_password`\s*\|\s*`([^`]+)`').Groups[1].Value
$env:ADMINPW = [regex]::Match($t, 'target_admin_password`\s*\|\s*`([^`]+)`').Groups[1].Value
if ($env:DEMOPW.Length -ne 36 -or $env:ADMINPW.Length -ne 36) { Write-Host 'STOP: password lengths are not 36'; return }

Push-Location $PSScriptRoot
try {
  if (-not (Test-Path 'node_modules')) {
    npm.cmd install
    if ($LASTEXITCODE -ne 0) { Write-Host 'STOP: npm install failed'; return }
  }
  for ($run = 1; $run -le $Repeat; $run++) {
    Write-Host "===== run $run of $Repeat ====="
    try { & $ResetScript -ResetOnly } catch { Write-Host ('STOP: reset failed: ' + $_.Exception.Message); break }
    Set-Location $PSScriptRoot  # the reset script changes the current folder
    try { & "$PSScriptRoot\cleanup_provisioned.ps1" } catch { Write-Host ('STOP: ' + $_.Exception.Message); break }

    if ($run -eq 1) {
      Invoke-WebRequest -UseBasicParsing "$api/openapi/v1.json" -OutFile 'openapi.local.json'
      New-Item -ItemType Directory -Force 'types' | Out-Null
      npm.cmd run types 2>&1 | Out-File -Encoding utf8 "$out\types.txt"
      npm.cmd run typecheck 2>&1 | Out-File -Encoding utf8 "$out\typecheck.txt"
      if ($LASTEXITCODE -ne 0) { Write-Host 'STOP: typecheck failed (see typecheck.txt)'; break }
    }

    $filter = @(); if ($Only) { $filter = @('--', $Only) }
      npm.cmd test @filter 2>&1 | Out-File -Encoding utf8 "$out\run${run}_cli.txt"
    Get-Content "$out\run${run}_cli.txt" -Tail 15
    try { & "$PSScriptRoot\cleanup_provisioned.ps1" } catch { Write-Host ('WARNING: ' + $_.Exception.Message) }

    $log = "$rep\apiB.out.log"
    if (Test-Path $log) {
      Select-String -Path $log -Pattern 'fail: |Exception' -Context 0,6 | Select-Object -Last 120 | Out-String -Width 220 | Out-File -Encoding utf8 "$out\run${run}_api_errors.txt"
    }
  }
} finally {
  Pop-Location
  foreach ($file in Get-ChildItem "$out\*.txt") {
    $text = [string](Get-Content $file.FullName -Raw -Encoding UTF8)
    $text = $text -replace 'Bearer\s+[A-Za-z0-9._\-]+', 'Bearer ***'
    $text = $text -replace '("?(accessToken|refreshToken|password)"?\s*[:=]\s*)"[^"]*"', '$1"***"'
    foreach ($s in @($env:DEMOPW, $env:ADMINPW)) { if ($s) { $text = $text.Replace($s, '***') } }
    Set-Content -Path $file.FullName -Value $text -Encoding UTF8
  }
  # One line per run of this script, to read the nightly results at a glance.
  $summary = (Select-String -Path "$out\run*_cli.txt" -Pattern '^\s+\d+ (passed|failed|flaky|did not run)' -ErrorAction SilentlyContinue | ForEach-Object { $_.Line.Trim() }) -join '; '
  if (-not $summary) { $summary = 'STOPPED before the tests (see the folder)' }
  $commit = git -C $PSScriptRoot rev-parse --short HEAD 2>$null
  Add-Content -Path "$rep\e2e_history.txt" -Encoding UTF8 -Value ((Get-Date -Format 's') + "  commit=$commit  $summary  $out")
  if (Test-Path "$out\*.txt") {
    Compress-Archive -Path "$out\*.txt" -DestinationPath "$out.zip" -Force
    Write-Host "send me this file: $out.zip"
  }
}
