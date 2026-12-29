<#
.SYNOPSIS  Tests scripts/sms-connect.ps1 against a local Msegat stub (Credits.php) with fake keys and a throwaway
           user-secrets id. Never touches the staging secrets or Msegat. Owner: Tech Lead (p9 M2 t5).
.EXAMPLE   pwsh scripts/test-sms-connect.ps1
#>
$ErrorActionPreference = 'Stop'
$port = Get-Random -Minimum 20000 -Maximum 40000
$prefix = "http://localhost:$port/"
$testId = 'dsr-sms-connect-test-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
$connect = Join-Path $PSScriptRoot 'sms-connect.ps1'
$fails = 0

# Stub: Credits.php answers 272.6 for key "good-key", M0002 otherwise.
$job = Start-Job -ArgumentList $prefix -ScriptBlock {
  param($prefix)
  $l = [Net.HttpListener]::new(); $l.Prefixes.Add($prefix); $l.Start()
  try {
    while ($true) {
      $c = $l.GetContext()
      $body = [IO.StreamReader]::new($c.Request.InputStream).ReadToEnd() | ConvertFrom-Json
      $text = if ($c.Request.Url.AbsolutePath -eq '/Credits.php' -and $body.apiKey -eq 'good-key') { '272.6' } else { 'M0002' }
      $bytes = [Text.Encoding]::UTF8.GetBytes($text)
      $c.Response.OutputStream.Write($bytes, 0, $bytes.Length); $c.Response.Close()
    }
  } finally { $l.Stop() }
}
$ready = $false
foreach ($i in 1..40) {
  try { Invoke-WebRequest -Method Post -Uri "${prefix}Credits.php" -Body '{}' -TimeoutSec 2 -UseBasicParsing | Out-Null; $ready = $true; break } catch { Start-Sleep -Milliseconds 250 }
}
if (-not $ready) { Write-Host "stub did not start: $((Receive-Job $job 2>&1) -join ' ')" -ForegroundColor Red; Stop-Job $job; Remove-Job $job -Force; exit 1 }

function Check($name, $ok) { if ($ok) { Write-Host "PASS $name" } else { Write-Host "FAIL $name" -ForegroundColor Red; Write-Host "  output: $($out.Trim())"; $script:fails++ } }
function Secrets { $m = @{}; foreach ($line in (& dotnet user-secrets list --id $testId 2>$null)) { $i = $line.IndexOf(' = '); if ($i -gt 0) { $m[$line.Substring(0, $i)] = $line.Substring($i + 3) } }; $m }

try {
  $env:DSR_SMSCONNECT_TEST_USER = 'fake-user'
  $env:DSR_SMSCONNECT_TEST_KEY = 'bad-key'
  $out = & pwsh -NoProfile -File $connect -BaseUrl $prefix -SecretsId $testId 2>&1 | Out-String
  Check 'wrong key refused (M0002), nothing saved' ($LASTEXITCODE -ne 0 -and $out -match 'M0002' -and (Secrets).Count -eq 0)
  Check 'wrong key not printed' ($out -notmatch 'bad-key' -and $out -notmatch 'fake-user')

  $env:DSR_SMSCONNECT_TEST_KEY = 'good-key'
  $out = & pwsh -NoProfile -File $connect -BaseUrl $prefix -SecretsId $testId 2>&1 | Out-String
  $s = Secrets
  Check 'good key: OK + balance printed' ($LASTEXITCODE -eq 0 -and $out -match 'OK - Msegat connected\. Balance: 272\.6')
  Check 'good key not printed' ($out -notmatch 'good-key' -and $out -notmatch 'fake-user')
  Check 'secrets stored' ($s['Senders:Sms:Provider'] -eq 'Msegat' -and $s['Senders:Sms:Msegat:UserName'] -eq 'fake-user' -and $s['Senders:Sms:Msegat:ApiKey'] -eq 'good-key')

  $out = & pwsh -NoProfile -File $connect -Revert -BaseUrl $prefix -SecretsId $testId 2>&1 | Out-String
  Check 'revert removes the keys' ($LASTEXITCODE -eq 0 -and (Secrets).Count -eq 0)
} finally {
  Remove-Item Env:DSR_SMSCONNECT_TEST_USER, Env:DSR_SMSCONNECT_TEST_KEY -ErrorAction SilentlyContinue
  & dotnet user-secrets clear --id $testId | Out-Null
  $secretsDir = Join-Path $env:APPDATA "Microsoft\UserSecrets\$testId"
  if (Test-Path $secretsDir) { Remove-Item $secretsDir -Recurse -Force }
  Stop-Job $job; Remove-Job $job -Force
}
if ($fails) { Write-Host "$fails check(s) failed" -ForegroundColor Red; exit 1 }
Write-Host 'all sms-connect checks passed' -ForegroundColor Green
