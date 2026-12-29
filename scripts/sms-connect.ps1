<#
.SYNOPSIS  Connects staging to Msegat (p9 M2 t5). The client types the Msegat user name and API key (hidden input);
           the script checks them against Msegat's balance endpoint, stores them ONLY in the staging user-secrets
           (outside the repo), switches staging SMS to Msegat and restarts the API. Prints only OK + the balance.
.EXAMPLE   pwsh scripts/sms-connect.ps1                 # connect (asks for user name + API key)
           pwsh scripts/sms-connect.ps1 -Revert         # remove the Msegat keys, back to the dev SMS sender
           pwsh scripts/sms-connect.ps1 -NoRestart      # store only; next deploy-api.ps1 picks them up
.NOTES     Owner: Tech Lead. Never paste the key in a chat or a file. If the key leaks, regenerate it in Msegat and
           run this script again. The sender name and the OTP text come from appsettings.Staging.json
           (auth-mseg / "Pin Code is: {code}", 4 digits) - the free Msegat test only accepts that text.
           Test-only: -BaseUrl http://localhost:<port>/ with -SecretsId <test id> and the environment variables
           DSR_SMSCONNECT_TEST_USER / DSR_SMSCONNECT_TEST_KEY (accepted only when -BaseUrl is localhost).
#>
[CmdletBinding()]
param(
  [ValidateSet('staging')][string]$Environment = 'staging',
  [switch]$Revert,
  [switch]$NoRestart,
  [string]$BaseUrl = 'https://www.msegat.com/gw/',
  [string]$SecretsId
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_env.ps1')
$e = Get-DsrEnvironment $Environment
if (-not $SecretsId) { $SecretsId = $e.SecretsId }
$keys = 'Senders:Sms:Provider', 'Senders:Sms:Msegat:UserName', 'Senders:Sms:Msegat:ApiKey'
$isLocalTest = ([Uri]$BaseUrl).IsLoopback

function Restart-Api {
  if ($NoRestart -or $isLocalTest) { Write-Host 'API not restarted (run: pwsh scripts/deploy-api.ps1 -Environment staging -StartOnly)'; return }
  & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'deploy-api.ps1') -Environment $Environment -StartOnly | Out-Null
  if ($LASTEXITCODE -ne 0) { Write-Host 'API restart failed: see the staging api logs, or roll back with deploy-api.ps1 -Rollback' -ForegroundColor Red; exit 1 }
  Write-Host 'staging API restarted' -ForegroundColor Green
}

if ($Revert) {
  foreach ($k in $keys) { & dotnet user-secrets remove $k --id $SecretsId | Out-Null }
  Write-Host 'OK - Msegat keys removed; staging SMS goes back to the dev sender (dev-outbox).' -ForegroundColor Green
  Restart-Api
  exit 0
}

function ConvertFrom-Secure([Security.SecureString]$s) {
  $p = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)
  try { [Runtime.InteropServices.Marshal]::PtrToStringBSTR($p) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($p) }
}

if ($isLocalTest -and $env:DSR_SMSCONNECT_TEST_USER -and $env:DSR_SMSCONNECT_TEST_KEY) {
  $user = $env:DSR_SMSCONNECT_TEST_USER; $key = $env:DSR_SMSCONNECT_TEST_KEY
} else {
  Write-Host 'Msegat connection for STAGING. Typing is hidden; nothing is shown or written to the repo.'
  $user = ConvertFrom-Secure (Read-Host 'Msegat user name' -AsSecureString)
  $key = ConvertFrom-Secure (Read-Host 'Msegat API key' -AsSecureString)
}
$user = $user.Trim(); $key = $key.Trim()
if (-not $user -or -not $key) { Write-Host 'user name and API key are both required; nothing was saved' -ForegroundColor Red; exit 1 }

# 1. Check the credentials with the balance endpoint (sends no SMS, costs nothing).
$body = @{ userName = $user; apiKey = $key; msgEncoding = 'UTF8' } | ConvertTo-Json -Compress
try {
  $content = (Invoke-WebRequest -Method Post -Uri ($BaseUrl.TrimEnd('/') + '/Credits.php') -ContentType 'application/json; charset=utf-8' -Body $body -TimeoutSec 20 -UseBasicParsing).Content
  $answer = $(if ($content -is [byte[]]) { [Text.Encoding]::UTF8.GetString($content) } else { [string]$content }).Trim()
} catch {
  Write-Host "could not reach Msegat ($($_.Exception.GetType().Name)); nothing was saved" -ForegroundColor Red; exit 1
}
$balance = 0.0
if (-not [double]::TryParse($answer, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$balance)) {
  $code = if ($answer -match '^[A-Z]?\d{1,5}$') { $answer } else { 'unexpected answer' }
  $hint = switch ($code) {
    'M0002' { 'wrong user name or API key' }
    'M0001' { 'a field is missing' }
    'M0037' { 'Msegat only accepts registered IPs: add this server''s public IP in Msegat or turn the IP limit off' }
    default { 'see the Msegat panel' }
  }
  Write-Host "Msegat refused the credentials (${code}: $hint); nothing was saved" -ForegroundColor Red; exit 1
}

# 2. Store in the user-secrets of the environment (JSON through stdin: the values never appear on a command line).
$json = @{ 'Senders:Sms:Provider' = 'Msegat'; 'Senders:Sms:Msegat:UserName' = $user; 'Senders:Sms:Msegat:ApiKey' = $key } | ConvertTo-Json -Compress
$json | & dotnet user-secrets set --id $SecretsId | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Host 'saving to user-secrets failed' -ForegroundColor Red; exit 1 }
$user = $null; $key = $null; $json = $null; $body = $null

Write-Host ("OK - Msegat connected. Balance: {0} points." -f $balance.ToString([Globalization.CultureInfo]::InvariantCulture)) -ForegroundColor Green
Restart-Api
