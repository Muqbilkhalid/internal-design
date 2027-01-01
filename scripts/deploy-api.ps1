<#
.SYNOPSIS  Manual deploy of the API to a local environment (today: staging on this server, no Docker, no CI/CD).
           Publishes Release, swaps the folder (previous kept for rollback), restarts the process on its port with
           the environment's secrets passed as environment variables, and waits for /health/ready. Owner: Tech Lead.
.EXAMPLE   pwsh scripts/deploy-api.ps1 -Environment staging
           pwsh scripts/deploy-api.ps1 -Environment staging -Rollback   # start the previous build again
           pwsh scripts/deploy-api.ps1 -Environment staging -Stop
.NOTES     Run scripts/migrate.ps1 -Environment staging first. Cloud deploys use infra/cloud (when the cloud is chosen).
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)][ValidateSet('staging')][string]$Environment,
  [switch]$Rollback, [switch]$Stop, [switch]$StartOnly, [switch]$DevPush, [switch]$DevSms
)
. (Join-Path $PSScriptRoot '_env.ps1')
$e = Get-DsrEnvironment $Environment
$current = Join-Path $e.Root 'api'
$previous = Join-Path $e.Root 'api-prev'

Stop-DsrProcess $e 'api'
if ($Stop) { exit 0 }

if ($Rollback) {
  if (-not (Test-Path $previous)) { Write-Host 'no previous build to roll back to' -ForegroundColor Red; exit 1 }
  Write-Step "[$Environment] rollback: api-prev -> api"
  $failed = Join-Path $e.Root 'api-failed'
  if (Test-Path $failed) { Remove-Item $failed -Recurse -Force }
  if (Test-Path $current) { Move-Item $current $failed }
  Move-Item $previous $current
} elseif (-not $StartOnly) {
  Write-Step "[$Environment] dotnet publish (Release)"
  $next = Join-Path $e.Root 'api-next'
  if (Test-Path $next) { Remove-Item $next -Recurse -Force }
  & dotnet publish $ApiProject -c Release -o $next --nologo | Out-Host
  if ($LASTEXITCODE -ne 0) { Write-Host 'publish failed; the running build was not changed' -ForegroundColor Red; exit 1 }
  if (Test-Path $previous) { Remove-Item $previous -Recurse -Force }
  if (Test-Path $current) { Move-Item $current $previous }
  Move-Item $next $current
  Set-Content (Join-Path $current 'DEPLOYED.txt') ("{0:u} commit {1}" -f (Get-Date), (& git -C $RepoRoot rev-parse --short HEAD 2>$null))
}

Write-Step "[$Environment] start API on http://localhost:$($e.ApiPort)"
if (-not (Test-PortFree $e.ApiPort)) { Write-Host "port $($e.ApiPort) is in use" -ForegroundColor Red; exit 1 }
$s = Get-DsrSecrets $e
foreach ($k in 'ConnectionStrings:Default', 'Jwt:PrivateKey') {
  if (-not $s.ContainsKey($k)) { Write-Host "$k missing in user-secrets '$($e.SecretsId)': run scripts/migrate.ps1 -Environment $Environment" -ForegroundColor Red; exit 1 }
}
# The API gets only what it needs at run time (no migrator credentials).
$urls = @("http://localhost:$($e.ApiPort)")
if ($e.PSObject.Properties['ApiExtraHosts']) { $urls += $e.ApiExtraHosts | ForEach-Object { "http://$($_):$($e.ApiPort)" } }
Write-Step "[$Environment] listen on $($urls -join ', ')"
$runEnv = @{
  ASPNETCORE_ENVIRONMENT        = $e.AspNetEnv
  ASPNETCORE_URLS               = ($urls -join ';')
  ConnectionStrings__Default    = $s['ConnectionStrings:Default']
  Jwt__PrivateKey               = $s['Jwt:PrivateKey']
}
if ($s.ContainsKey('ConnectionStrings:Retention')) { $runEnv['ConnectionStrings__Retention'] = $s['ConnectionStrings:Retention'] }
# Test-support endpoint (staging only; p8 M6 t17): the key lives in %LOCALAPPDATA%\dsr\secrets\test-support-key.txt
# (generated here when missing, never printed or committed). Tests read it from there or from DSR_TEST_SUPPORT_KEY.
$tsDir = Join-Path $env:LOCALAPPDATA 'dsr\secrets'
$tsFile = Join-Path $tsDir 'test-support-key.txt'
if (-not (Test-Path $tsFile)) {
  New-Item -ItemType Directory -Force $tsDir | Out-Null
  $bytes = [byte[]]::new(32); [Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
  Set-Content -Path $tsFile -Value ([Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')) -NoNewline
  Write-Host "generated a new test-support key file: $tsFile" -ForegroundColor Yellow
}
$runEnv['TestSupport__Enabled'] = 'true'
$runEnv['TestSupport__ApiKey'] = (Get-Content $tsFile -Raw).Trim()
# Fake KSA test phone for the mobile OTP tests (not a real number, not a secret): linked to uat-client-en@dsr.local on staging.
$runEnv['TestSupport__AllowedPhones__0'] = '+966500000099'
# p11 M3: fresh fake numbers per lock/auth test (+966500000150..199), so one number never hits the OTP rate limit or a lock.
150..199 | ForEach-Object { $runEnv["TestSupport__AllowedPhones__$($_ - 149)"] = '+966500000{0:000}' -f $_ }
# p9 M1: real push through FCM when the Firebase service-account key is on this server (outside the repo, never printed).
# Email stays Dev and storage stays Local (disk) until the client has an SMTP account / bucket. -DevPush keeps the dev push sender.
$fcmKey = Get-ChildItem (Join-Path $env:LOCALAPPDATA 'dsr\firebase') -Filter '*-firebase-adminsdk-*.json' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($fcmKey -and -not $DevPush) {
  $runEnv['Senders__Push__Provider'] = 'Fcm'
  $runEnv['Senders__Push__Fcm__CredentialsPath'] = $fcmKey.FullName
  Write-Step "[$Environment] push: Fcm (service-account key file found)"
} else {
  Write-Step "[$Environment] push: Dev sender"
}
# p9 M2: real SMS through Msegat once the client ran scripts/sms-connect.ps1 (keys only in user-secrets, never printed).
# Sender name, OTP text and code length come from appsettings.Staging.json. -DevSms keeps the dev SMS sender.
if ($s['Senders:Sms:Provider'] -eq 'Msegat' -and $s['Senders:Sms:Msegat:UserName'] -and $s['Senders:Sms:Msegat:ApiKey'] -and -not $DevSms) {
  $runEnv['Senders__Sms__Provider'] = 'Msegat'
  $runEnv['Senders__Sms__Msegat__UserName'] = $s['Senders:Sms:Msegat:UserName']
  $runEnv['Senders__Sms__Msegat__ApiKey'] = $s['Senders:Sms:Msegat:ApiKey']
  Write-Step "[$Environment] sms: Msegat (keys from user-secrets)"
} else {
  Write-Step "[$Environment] sms: Dev sender"
}
$api = Start-DsrProcess 'dotnet' @('Platform.Api.dll') $current $runEnv (Join-Path $e.Root 'logs/api')
Save-Pid $e 'api' $api.Id
if (-not (Wait-Http "http://localhost:$($e.ApiPort)/health/ready" 90)) {
  Write-Host "API not ready; logs: $($e.Root)\logs\api.*.log. Roll back: pwsh scripts/deploy-api.ps1 -Environment $Environment -Rollback" -ForegroundColor Red
  exit 1
}
Write-Host "[$Environment] API deployed: http://localhost:$($e.ApiPort)/health/ready 200 (pid $($api.Id))" -ForegroundColor Green
