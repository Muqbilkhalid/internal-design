<#
.SYNOPSIS  B0 smoke tests on a running local environment (dev or staging): health, seed data, sign-in per role,
           401/403, token refresh, and the web (AR/EN + RTL). Prints PASS/FAIL/SKIP per SMK id; exit 1 on any FAIL.
           Cases: docs/testing/b0-smoke-cases.md. Owner: QA / Tech Lead.
.DESCRIPTION
  Assumes the environment is already running (dev.ps1 -Detach, or deploy-api/deploy-web -Environment staging).
  Passwords are generated per run and passed to DbTool / npm through environment variables only: nothing is written
  to a file, the console or the run log. Test accounts: admin@dsr.local (password reset on each run),
  qa-smoke-client@dsr.local (API cases) and qa-smoke-web@dsr.local (web cases, created by verify:signin).
  Admin sign-in completes the email MFA step with the code read from the dev outbox (-OutboxDir; dev and staging
  share %LOCALAPPDATA%\Platform\dev-outbox). SMK-11/15/34 use qa-p3m6-freelancer@dsr.local, created by an admin
  invitation that the script accepts (token from the outbox). Mobile and manual cases are not run here.
.EXAMPLE   pwsh scripts/smoke.ps1 -Environment dev
           pwsh scripts/smoke.ps1 -Environment staging -SkipWebTest
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)][ValidateSet('dev', 'staging')][string]$Environment,
  [string]$ApiUrl, [string]$WebUrl,
  [string]$OutboxDir,     # dev outbox root; default %LOCALAPPDATA%\Platform\dev-outbox (dev and staging write to the same folder)
  [switch]$SkipWebTest,   # skip `npm run verify:signin` (SMK-31..33)
  [string]$LogDir         # optional: also write the table to <LogDir>\<date>-<env>.md (default docs/testing/smoke)
)
. (Join-Path $PSScriptRoot '_env.ps1')
$ErrorActionPreference = 'Continue'
$e = Get-DsrEnvironment $Environment
if (-not $ApiUrl) { $ApiUrl = "http://localhost:$($e.ApiPort)" }
if (-not $WebUrl) { $WebUrl = "http://localhost:$($e.WebPort)" }
$ApiUrl = $ApiUrl.TrimEnd('/'); $WebUrl = $WebUrl.TrimEnd('/')
if (-not $OutboxDir) { $OutboxDir = Join-Path $env:LOCALAPPDATA 'Platform\dev-outbox' }
if (-not $LogDir) { $LogDir = Join-Path $RepoRoot 'docs/testing/smoke' }

$results = [System.Collections.Generic.List[object]]::new()
function Add-Smoke([string]$Id, [string]$Step, [string]$Status, [string]$Detail = '') {
  $results.Add([pscustomobject]@{ Id = $Id; Step = $Step; Status = $Status; Detail = $Detail })
  $color = @{ PASS = 'Green'; FAIL = 'Red'; SKIP = 'Yellow' }[$Status]
  Write-Host ("[{0}] {1,-7} {2,-22} {3}" -f $Status, $Id, $Step, $Detail) -ForegroundColor $color
}
function Fail([string]$Message) { throw $Message }
# A case body returns its PASS detail and calls Fail 'why' (throws) when the check does not hold.
function Test-Case([string]$Id, [string]$Step, [scriptblock]$Body) {
  try { $r = & $Body; Add-Smoke $Id $Step 'PASS' ([string]($r | Select-Object -Last 1)) }
  catch { Add-Smoke $Id $Step 'FAIL' $_.Exception.Message }
}
# Returns @{ Status; Body (parsed JSON or $null); Text }.
function Invoke-Api([string]$Method, [string]$Path, $Body = $null, [string]$Token) {
  $h = @{}; if ($Token) { $h['Authorization'] = "Bearer $Token" }
  $p = @{ Uri = "$ApiUrl$Path"; Method = $Method; Headers = $h; SkipHttpErrorCheck = $true; TimeoutSec = 30 }
  if ($null -ne $Body) { $p['Body'] = ($Body | ConvertTo-Json -Depth 5); $p['ContentType'] = 'application/json' }
  $r = Invoke-WebRequest @p
  # problem+json comes back as bytes in PowerShell: always decode the raw stream.
  $text = [Text.Encoding]::UTF8.GetString($r.RawContentStream.ToArray())
  $json = $null; try { if ($text) { $json = $text | ConvertFrom-Json -Depth 8 } } catch { }
  [pscustomobject]@{ Status = [int]$r.StatusCode; Body = $json; Text = $text }
}
function New-TestPassword { 'Sm!' + (-join ((48..57) + (65..90) + (97..122) | Get-Random -Count 20 | ForEach-Object { [char]$_ })) + 'aZ9' }
function Get-Prop($o, [string]$Name) { if ($null -eq $o) { return $null }; $p = $o.PSObject.Properties | Where-Object { $_.Name -ieq $Name } | Select-Object -First 1; if ($p) { $p.Value } }

# Newest outbox message (kind email|sms) to $To with $Template, written since $Since; polls up to ~16 s. Returns the parsed JSON or $null.
function Get-OutboxMail([string]$To, [string]$Template, [datetime]$Since, [string]$Kind = 'email') {
  $dir = Join-Path $OutboxDir $Kind
  for ($i = 0; $i -lt 40; $i++) {
    $files = @(Get-ChildItem $dir -Filter "*-$To.json" -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTimeUtc -ge $Since.ToUniversalTime() } | Sort-Object Name -Descending)
    foreach ($f in $files) { $m = Get-Content $f.FullName -Raw | ConvertFrom-Json; if ($m.Template -eq $Template) { return $m } }
    Start-Sleep -Milliseconds 400
  }
  return $null
}
# Email + password sign-in; completes the email MFA step when the API asks for it (admins). Returns the last Invoke-Api result.
function Invoke-SignIn([string]$Email, [string]$Password) {
  $t0 = (Get-Date).AddSeconds(-2)
  $r = Invoke-Api POST '/api/v1/auth/login/email' @{ email = $Email; password = $Password; clientType = 'web' }
  if ($r.Status -eq 200 -and (Get-Prop $r.Body 'mfaRequired') -eq $true) {
    $m = Get-OutboxMail $Email 'admin-mfa' $t0
    if (-not $m) { Fail "no admin-mfa email in $OutboxDir\email for $Email" }
    $r = Invoke-Api POST '/api/v1/auth/mfa/verify' @{ mfaToken = (Get-Prop $r.Body 'mfaToken'); code = $m.Data.code }
  }
  return $r
}

# DbTool with a private environment (secrets store, optional new password). Returns @{ Exit; Output }.
function Invoke-Tool([string[]]$Arguments, [hashtable]$ExtraEnv = @{}) {
  $vars = @{ DSR_SECRETS_ID = $e.SecretsId } + $ExtraEnv
  $saved = @{}
  foreach ($k in $vars.Keys) { $saved[$k] = [Environment]::GetEnvironmentVariable($k); [Environment]::SetEnvironmentVariable($k, $vars[$k]) }
  try {
    $out = & dotnet run --project $DbToolProject -- @Arguments 2>&1 | Out-String
    [pscustomobject]@{ Exit = [int]$LASTEXITCODE; Output = $out }
  } finally { foreach ($k in $saved.Keys) { [Environment]::SetEnvironmentVariable($k, $saved[$k]) } }
}
function Set-AccountPassword([string]$Email, [string]$Password) {
  $r = Invoke-Tool @('set-password', '--email', $Email) @{ DSR_NEW_PASSWORD = $Password }
  return ($r.Exit -eq 0 -and $r.Output -match 'Password updated')
}

Write-Host "B0 smoke on $Environment  api=$ApiUrl  web=$WebUrl  $(Get-Date -Format 'yyyy-MM-dd HH:mm')" -ForegroundColor Cyan

# --- the environment must be running ---------------------------------------------------------------------------
$live = $null; try { $live = Invoke-WebRequest "$ApiUrl/health/live" -SkipHttpErrorCheck -TimeoutSec 10 } catch { }
if (-not $live) {
  Write-Host "The API is not reachable at $ApiUrl. Start it first: " -ForegroundColor Red -NoNewline
  Write-Host $(if ($Environment -eq 'dev') { 'pwsh scripts/dev.ps1 -Detach > dev.log 2>&1' } else { 'pwsh scripts/deploy-api.ps1 -Environment staging -StartOnly > api.log 2>&1' })
  exit 2
}

# --- SMK-01..03 health -----------------------------------------------------------------------------------------
Test-Case 'SMK-01' 'health-live' { $r = Invoke-Api GET '/health/live'; if ($r.Status -eq 200 -and $r.Text -match 'Healthy') { "200 $($r.Text)" } else { Fail "got $($r.Status) $($r.Text)" } }
Test-Case 'SMK-02' 'health-ready' { $r = Invoke-Api GET '/health/ready'; if ($r.Status -eq 200 -and $r.Text -match 'Healthy') { "200 $($r.Text)" } else { Fail "got $($r.Status) $($r.Text)" } }
if ($Environment -eq 'staging') {
  Test-Case 'SMK-03' 'health-web-proxy' {
    $r = Invoke-WebRequest "$WebUrl/health/ready" -SkipHttpErrorCheck -TimeoutSec 10
    if ($r.StatusCode -eq 200) { '200 via web host' } else { Fail "got $($r.StatusCode)" }
  }
} else { Add-Smoke 'SMK-03' 'health-web-proxy' 'SKIP' 'N/A on dev (Vite proxies /api only)' }

# --- SMK-04, 06, 07 seed data (DbTool verify) -----------------------------------------------------------------
$v = Invoke-Tool @('verify')
$vo = $v.Output
Test-Case 'SMK-04' 'seed-catalog' { if ($vo -match 'active (seeded )?catalog services\s*:\s*16\b' -and $v.Exit -eq 0) { '16 active catalog services, VERIFY OK' } else { Fail ("verify exit $($v.Exit): " + (($vo -split "`n" | Where-Object { $_ -match 'catalog|FAIL' }) -join ' | ')) } }
Test-Case 'SMK-06' 'seed-verify' {
  $bad = @()
  if ($vo -notmatch 'tables \(app, without history\)\s*:\s*55\b') { $bad += 'tables != 55' }
  if ($vo -notmatch 'confirmed retention policies\s*:\s*15\b') { $bad += 'retention policies != 15' }
  if ($vo -notmatch 'not owned by dsr_owner:\s*0\b') { $bad += 'objects not owned by dsr_owner' }
  if ($vo -notmatch "normalize_search.*:\s*True") { $bad += 'Arabic normalize check' }
  if ($bad) { Fail ($bad -join '; ') } else { '55 tables, 15 retention policies, 0 foreign-owned objects, normalize True' }
}
Test-Case 'SMK-07' 'seed-verify' { if ($vo -match 'service_status_history as dsr_app: rejected, SQLSTATE 42501') { 'UPDATE refused, SQLSTATE 42501' } else { Fail 'append-only check missing or not rejected' } }
Add-Smoke 'SMK-05' 'seed-catalog-details' 'SKIP' 'not automated (AR/EN names, needs-design flags): manual query, see m6-verification'

# --- accounts -----------------------------------------------------------------------------------------------------
$adminEmail = 'admin@dsr.local'; $adminPw = New-TestPassword
$clientEmail = 'qa-smoke-client@dsr.local'; $clientPw = New-TestPassword
$flEmail = 'qa-p3m6-freelancer@dsr.local'; $flPw = New-TestPassword
$adminOk = Set-AccountPassword $adminEmail $adminPw
if (-not $adminOk) { Write-Host 'Could not set the admin password through DbTool (is the admin bootstrapped?).' -ForegroundColor Red }

# --- SMK-08 anonymous -----------------------------------------------------------------------------------------
Test-Case 'SMK-08' 'anon-401' {
  $r = Invoke-Api GET '/api/v1/me'
  if ($r.Status -eq 401 -and ($r.Text -match 'unauthenticated')) { '401 unauthenticated' } else { Fail "got $($r.Status) $($r.Text)" }
}

# --- SMK-09 admin sign-in -------------------------------------------------------------------------------------
$adminToken = $null
Test-Case 'SMK-09' 'signin-admin' {
  if (-not $adminOk) { Fail 'admin password could not be set' }
  $r = Invoke-SignIn $adminEmail $adminPw
  if ($r.Status -ne 200) { Fail "login/MFA got $($r.Status) $($r.Text)" }
  $script:adminToken = Get-Prop $r.Body 'accessToken'
  $exp = Get-Prop $r.Body 'expiresIn'
  $me = Invoke-Api GET '/api/v1/me' -Token $script:adminToken
  $roles = @(Get-Prop $me.Body 'roles') -join ','
  if ($me.Status -eq 200 -and $roles -match 'Admin' -and $exp -eq 900) { "200 after email MFA, expiresIn $exp, roles $roles" } else { Fail "me $($me.Status) roles '$roles' expiresIn $exp" }
}

# --- SMK-10 client sign-up and sign-in ----------------------------------------------------------------------
$clientToken = $null; $clientRefresh = $null
Test-Case 'SMK-10' 'signup-client' {
  $body = @{ fullName = 'QA Smoke Client'; email = $clientEmail; password = $clientPw; preferredLanguage = 'AR'; clientType = 'web'
             acceptTerms = $true; acceptPrivacy = $true; termsVersion = '1.0'; privacyVersion = '1.0'; marketingOptIn = $false }
  $since = Get-Date
  $r = Invoke-Api POST '/api/v1/auth/register/email' $body
  if ($r.Status -eq 201) {
    # p8 M7: no tokens at sign-up; sign-in is refused until the emailed 6-digit code is verified
    if (Get-Prop $r.Body 'accessToken') { Fail 'sign-up returned tokens' }
    $early = Invoke-Api POST '/api/v1/auth/login/email' @{ email = $clientEmail; password = $clientPw; clientType = 'mobile' }
    if ($early.Status -ne 403 -or (Get-Prop $early.Body 'code') -ne 'email_not_verified') { Fail "unverified sign-in got $($early.Status)" }
    $mail = Get-OutboxMail $clientEmail 'email-verification' $since
    if (-not $mail) { Fail 'no verification email in the dev outbox' }
    $v = Invoke-Api POST '/api/v1/auth/verify-email' @{ email = $clientEmail; code = $mail.Data.code }
    if ($v.Status -ne 200) { Fail "verify-email got $($v.Status)" }
    return '201 (new account), 403 before the code, code verified'
  }
  # Fixed test account from an earlier run: reset its password and go on.
  if ($r.Status -in 400, 409, 422 -and (Set-AccountPassword $clientEmail $clientPw)) { return "register $($r.Status) (account exists from an earlier run; password reset)" }
  "register got $($r.Status) $($r.Text)"
}
Test-Case 'SMK-10' 'signin-client' {
  # clientType 'mobile': a web sign-in puts the refresh token in an HttpOnly cookie (B1), this script needs it in the body.
  $r = Invoke-Api POST '/api/v1/auth/login/email' @{ email = $clientEmail; password = $clientPw; clientType = 'mobile' }
  if ($r.Status -eq 403 -and (Get-Prop $r.Body 'code') -eq 'email_not_verified') {
    # p8 M7: the fixed test account from before the rule may be unverified: verify it with a fresh code
    $since = Get-Date
    $null = Invoke-Api POST '/api/v1/auth/verify-email/resend' @{ email = $clientEmail }
    $mail = Get-OutboxMail $clientEmail 'email-verification' $since
    if (-not $mail) { Fail 'login 403 email_not_verified and no new code in the dev outbox' }
    $null = Invoke-Api POST '/api/v1/auth/verify-email' @{ email = $clientEmail; code = $mail.Data.code }
    $r = Invoke-Api POST '/api/v1/auth/login/email' @{ email = $clientEmail; password = $clientPw; clientType = 'mobile' }
  }
  if ($r.Status -ne 200) { Fail "login got $($r.Status)" }
  $script:clientToken = Get-Prop $r.Body 'accessToken'; $script:clientRefresh = Get-Prop $r.Body 'refreshToken'
  $me = Invoke-Api GET '/api/v1/me' -Token $script:clientToken
  $roles = @(Get-Prop $me.Body 'roles') -join ','
  if ($me.Status -eq 200 -and $roles -eq 'Client') { "200, roles $roles" } else { Fail "me $($me.Status) roles '$roles'" }
}
# SMK-11: the admin invites a freelancer (POST /admin/freelancers), the invitation token comes from the outbox, the
# freelancer accepts it (sets a password) and signs in. A freelancer left over from an earlier run gets a new password.
$flToken = $null; $flReady = $false
Test-Case 'SMK-11' 'signin-freelancer' {
  if (-not $adminToken) { Fail 'no admin token (SMK-09 failed)' }
  $acceptBody = { param($tok) @{ token = $tok; password = $flPw; clientType = 'web'; acceptTerms = $true; acceptPrivacy = $true; termsVersion = '1.0'; privacyVersion = '1.0' } }
  $t0 = (Get-Date).AddSeconds(-2)
  $design = @((Invoke-Api GET '/api/v1/catalog/services').Body | Where-Object { (Get-Prop $_ 'type') -eq 'Design' } | Select-Object -First 1)
  $city = @((Invoke-Api GET '/api/v1/lookups/cities').Body | Select-Object -First 1)
  if (-not $design -or -not $city) { Fail 'catalog/cities lookup returned nothing' }
  $mobile = '+9665' + (Get-Random -Minimum 10000000 -Maximum 99999999)
  $c = Invoke-Api POST '/api/v1/admin/freelancers' @{ fullName = 'QA P3M6 Freelancer'; email = $flEmail; mobile = $mobile; preferredLanguage = 'AR'; cityIds = @($city[0].id); workRoles = @('Designer'); serviceIds = @($design[0].id) } $adminToken
  if ($c.Status -eq 201) {
    $m = Get-OutboxMail $flEmail 'invitation' $t0
    if (-not $m) { Fail "no invitation email in $OutboxDir\email" }
    $a = Invoke-Api POST '/api/v1/auth/invitations/accept' (& $acceptBody $m.Data.token)
    if ($a.Status -ne 200) { Fail "accept invitation got $($a.Status) $($a.Text)" }
    $how = 'created, invitation accepted'
  } elseif ($c.Status -eq 409 -and (Set-AccountPassword $flEmail $flPw)) { $how = 'exists from an earlier run, password reset' }
  else { Fail "create freelancer got $($c.Status) $($c.Text)" }
  $r = Invoke-Api POST '/api/v1/auth/login/email' @{ email = $flEmail; password = $flPw; clientType = 'web' }
  if ($r.Status -ne 200) { Fail "login got $($r.Status)" }
  $script:flToken = Get-Prop $r.Body 'accessToken'
  $me = Invoke-Api GET '/api/v1/me' -Token $script:flToken
  $roles = @(Get-Prop $me.Body 'roles') -join ','
  if ($me.Status -eq 200 -and $roles -eq 'Freelancer') { $script:flReady = $true; "200, roles $roles ($how)" } else { Fail "me $($me.Status) roles '$roles'" }
}

# --- SMK-12 wrong password ------------------------------------------------------------------------------------
Test-Case 'SMK-12' 'signin-bad' {
  $a = Invoke-Api POST '/api/v1/auth/login/email' @{ email = $clientEmail; password = 'Wrong-Passw0rd!x'; clientType = 'web' }
  $b = Invoke-Api POST '/api/v1/auth/login/email' @{ email = 'nobody-qa@dsr.local'; password = 'Wrong-Passw0rd!x'; clientType = 'web' }
  if ($a.Status -ne 401 -or $b.Status -ne 401) { Fail "got $($a.Status) / $($b.Status)" }
  if ((Get-Prop $a.Body 'detail') -ne (Get-Prop $b.Body 'detail') -or (Get-Prop $a.Body 'code') -ne (Get-Prop $b.Body 'code')) { Fail 'known and unknown email answer differently (user enumeration)' }
  if ($a.Text -match 'accessToken') { Fail 'token returned' }
  '401 for wrong password and unknown email, same answer'
}

# --- SMK-13..15 roles -----------------------------------------------------------------------------------------
Test-Case 'SMK-13' 'client-403-admin' {
  if (-not $clientToken) { Fail 'no client token (SMK-10 failed)' }
  $r = Invoke-Api GET '/api/v1/admin/clients' -Token $clientToken
  if ($r.Status -eq 403 -and $r.Text -match 'forbidden') { '403 forbidden' } else { Fail "got $($r.Status) $($r.Text)" }
}
Test-Case 'SMK-14' 'admin-200-clients' {
  if (-not $adminToken) { Fail 'no admin token (SMK-09 failed)' }
  # Search by the smoke client's email: the list holds many test clients, so the first page may not include it.
  $r = Invoke-Api GET "/api/v1/admin/clients?pageSize=100&q=$([uri]::EscapeDataString($clientEmail))" -Token $adminToken
  if ($r.Status -ne 200) { Fail "got $($r.Status)" }
  $emails = @(Get-Prop $r.Body 'items') | ForEach-Object { Get-Prop $_ 'email' }
  if ($null -eq (Get-Prop $r.Body 'total')) { Fail 'no total in the page' }
  if ($emails -contains $clientEmail) { "200, total $(Get-Prop $r.Body 'total'), lists the smoke client" } else { Fail "200 but the smoke client is not listed (total $(Get-Prop $r.Body 'total'))" }
}
Test-Case 'SMK-15' 'freelancer-403-admin' {
  if (-not $flToken) { Fail 'no freelancer token (SMK-11 failed)' }
  $r = Invoke-Api GET '/api/v1/admin/clients' -Token $flToken
  if ($r.Status -eq 403 -and $r.Text -match 'forbidden') { '403 forbidden' } else { Fail "got $($r.Status) $($r.Text)" }
}

# --- SMK-16 refresh and logout -------------------------------------------------------------------------------
Test-Case 'SMK-16' 'refresh-logout' {
  if (-not $clientRefresh) { Fail 'no refresh token' }
  $r = Invoke-Api POST '/api/v1/auth/refresh' @{ refreshToken = $clientRefresh }
  if ($r.Status -ne 200 -or -not (Get-Prop $r.Body 'accessToken')) { Fail "refresh got $($r.Status)" }
  $newRefresh = Get-Prop $r.Body 'refreshToken'
  if ($newRefresh -eq $clientRefresh) { Fail 'refresh token was not rotated' }
  $lo = Invoke-Api POST '/api/v1/auth/logout' @{ refreshToken = $newRefresh }
  if ($lo.Status -ne 204) { Fail "logout got $($lo.Status)" }
  $again = Invoke-Api POST '/api/v1/auth/refresh' @{ refreshToken = $newRefresh }
  $old = Invoke-Api POST '/api/v1/auth/refresh' @{ refreshToken = $clientRefresh }
  if ($again.Status -eq 401 -and $old.Status -eq 401) { 'rotated; after logout both refresh tokens give 401' } else { Fail "after logout: new $($again.Status), old $($old.Status)" }
}

# --- SMK-17..19 ------------------------------------------------------------------------------------------------
Test-Case 'SMK-17' 'signup-admin-email' {
  $r = Invoke-Api POST '/api/v1/auth/register/email' @{ fullName = 'Imposter'; email = $adminEmail; password = (New-TestPassword); preferredLanguage = 'EN'; clientType = 'web'
    acceptTerms = $true; acceptPrivacy = $true; termsVersion = '1.0'; privacyVersion = '1.0'; marketingOptIn = $false }
  if ($r.Status -ge 400 -and $r.Status -lt 500) { "refused with $($r.Status)" } else { Fail "got $($r.Status)" }
}
Test-Case 'SMK-18' 'signup-validation' {
  $bad = @()
  $r1 = Invoke-Api POST '/api/v1/auth/register/email' @{ fullName = 'X'; email = 'not-an-email'; password = (New-TestPassword); preferredLanguage = 'EN'; clientType = 'web'; acceptTerms = $true; acceptPrivacy = $true; termsVersion = '1.0'; privacyVersion = '1.0' }
  $r2 = Invoke-Api POST '/api/v1/auth/register/email' @{ fullName = 'X'; email = 'qa-short@dsr.local'; password = 'abc'; preferredLanguage = 'EN'; clientType = 'web'; acceptTerms = $true; acceptPrivacy = $true; termsVersion = '1.0'; privacyVersion = '1.0' }
  $r3 = Invoke-Api POST '/api/v1/auth/register/email' @{}
  foreach ($x in @(@('bad email', $r1), @('short password', $r2), @('empty body', $r3))) {
    if ($x[1].Status -notin 400, 422) { $bad += "$($x[0]): $($x[1].Status)" }
  }
  if ($bad) { Fail ($bad -join '; ') } else { "invalid email $($r1.Status), short password $($r2.Status), empty body $($r3.Status)" }
}
Test-Case 'SMK-19' 'api-version' {
  $a = Invoke-Api GET '/api/v1/me' -Token $adminToken
  $b = Invoke-Api GET '/api/me' -Token $adminToken
  if ($a.Status -eq 200 -and $b.Status -eq 404) { 'v1 200, unversioned 404' } else { Fail "v1 $($a.Status), unversioned $($b.Status)" }
}
# --- B2 API (projects) ---------------------------------------------------------------------------------------
Test-Case 'SMK-70' 'projects-anon-401' {
  $r = Invoke-Api GET '/api/v1/projects'
  if ($r.Status -eq 401) { '401 without a token' } else { Fail "got $($r.Status) $($r.Text)" }
}
Test-Case 'SMK-71' 'projects-client-200' {
  if (-not $clientToken) { Fail 'no client token (SMK-10 failed)' }
  $r = Invoke-Api GET '/api/v1/projects' -Token $clientToken
  if ($r.Status -eq 200) { "200, total $(Get-Prop $r.Body 'total')" } else { Fail "got $($r.Status) $($r.Text)" }
}
# --- B3 API (delivery and hand-over) -------------------------------------------------------------------------
$noSvc = '00000000-0000-0000-0000-000000000001'
Test-Case 'SMK-73' 'deliveries-anon-401' {
  $r = Invoke-Api GET "/api/v1/services/$noSvc/deliveries"
  if ($r.Status -eq 401) { '401 without a token' } else { Fail "got $($r.Status) $($r.Text)" }
}
Test-Case 'SMK-74' 'handover-approve-anon-401' {
  $r = Invoke-Api POST '/api/v1/client/handovers/approve' @{ serviceIds = @($noSvc) }
  if ($r.Status -eq 401) { '401 without a token' } else { Fail "got $($r.Status) $($r.Text)" }
}
Test-Case 'SMK-75' 'deliveries-client-unknown' {
  if (-not $clientToken) { Fail 'no client token (SMK-10 failed)' }
  $r = Invoke-Api GET "/api/v1/services/$noSvc/deliveries" -Token $clientToken
  if ($r.Status -in 403, 404 -and $r.Text -match 'not_found|forbidden') { "$($r.Status) for an unknown service (route live, no 5xx)" } else { Fail "got $($r.Status) $($r.Text)" }
}
# --- B4 API (chat, notifications, dashboards, search, hub) ----------------------------------------------------
$chatProject = $null
if ($adminToken) {
  $q = Invoke-Api GET '/api/v1/admin/queue?pageSize=1' -Token $adminToken
  $first = @(Get-Prop $q.Body 'items') | Select-Object -First 1
  if ($first) { $chatProject = Get-Prop $first 'projectId' }
}
Test-Case 'SMK-80' 'chat-anon-401' {
  $r = Invoke-Api GET "/api/v1/chats/unread"
  if ($r.Status -eq 401) { '401 without a token' } else { Fail "got $($r.Status)" }
}
Test-Case 'SMK-81' 'chat-unread-client' {
  if (-not $clientToken) { Fail 'no client token' }
  $r = Invoke-Api GET '/api/v1/chats/unread' -Token $clientToken
  if ($r.Status -eq 200) { "200 $($r.Text.Substring(0, [Math]::Min(80, $r.Text.Length)))" } else { Fail "got $($r.Status) $($r.Text)" }
}
if ($chatProject) {
  Test-Case 'SMK-82' 'chat-send-list-unread' {
    $text = 'smoke ' + [guid]::NewGuid().ToString('N').Substring(0, 8)
    $s = Invoke-Api POST "/api/v1/projects/$chatProject/messages" @{ body = $text } -Token $adminToken
    if ($s.Status -ne 201) { Fail "send got $($s.Status) $($s.Text)" }
    $l = Invoke-Api GET "/api/v1/projects/$chatProject/messages?limit=5" -Token $adminToken
    if ($l.Status -ne 200 -or $l.Text -notmatch [regex]::Escape($text)) { Fail "list got $($l.Status), message not found" }
    $m = Invoke-Api POST "/api/v1/projects/$chatProject/messages/read" @{} -Token $adminToken
    $u = Invoke-Api GET '/api/v1/chats/unread' -Token $adminToken
    if ($m.Status -ne 200 -or $u.Status -ne 200) { Fail "read $($m.Status), unread $($u.Status)" }
    'sent 201, listed, marked read 200, unread 200'
  }
  Test-Case 'SMK-83' 'chat-empty-400' {
    $r = Invoke-Api POST "/api/v1/projects/$chatProject/messages" @{ body = '   ' } -Token $adminToken
    if ($r.Status -eq 400 -and $r.Text -match 'body_or_attachment_required') { '400 body_or_attachment_required' } else { Fail "got $($r.Status) $($r.Text)" }
  }
} else {
  Add-Smoke 'SMK-82' 'chat-send-list-unread' 'SKIP' 'no project in the admin queue'
  Add-Smoke 'SMK-83' 'chat-empty-400' 'SKIP' 'no project in the admin queue'
}
Test-Case 'SMK-84' 'notifications' {
  if (-not $clientToken) { Fail 'no client token' }
  $l = Invoke-Api GET '/api/v1/notifications' -Token $clientToken
  $c = Invoke-Api GET '/api/v1/notifications/unread-count' -Token $clientToken
  $ra = Invoke-Api POST '/api/v1/notifications/read-all' @{} -Token $clientToken
  $p = Invoke-Api GET '/api/v1/me/notification-preferences' -Token $clientToken
  if ($l.Status -ne 200 -or $c.Status -ne 200 -or $ra.Status -notin 200, 204 -or $p.Status -ne 200) { Fail "list $($l.Status), count $($c.Status), read-all $($ra.Status), prefs $($p.Status)" }
  $put = Invoke-Api PUT '/api/v1/me/notification-preferences' ($p.Body) -Token $clientToken
  if ($put.Status -notin 200, 204) { Fail "prefs PUT got $($put.Status) $($put.Text)" }
  'list, unread-count, read-all, preferences GET/PUT ok'
}
Test-Case 'SMK-85' 'notifications-anon-401' {
  $r = Invoke-Api GET '/api/v1/notifications'
  if ($r.Status -eq 401) { '401 without a token' } else { Fail "got $($r.Status)" }
}
Test-Case 'SMK-86' 'dashboards-per-role' {
  if (-not ($clientToken -and $flToken -and $adminToken)) { Fail 'missing a token' }
  $c = Invoke-Api GET '/api/v1/dashboard/client' -Token $clientToken
  $f = Invoke-Api GET '/api/v1/dashboard/freelancer' -Token $flToken
  $a = Invoke-Api GET '/api/v1/admin/dashboard' -Token $adminToken
  $x = Invoke-Api GET '/api/v1/admin/dashboard' -Token $clientToken
  if ($c.Status -ne 200 -or $f.Status -ne 200 -or $a.Status -ne 200) { Fail "client $($c.Status), freelancer $($f.Status), admin $($a.Status)" }
  if ($x.Status -ne 403) { Fail "client on admin dashboard got $($x.Status)" }
  'client 200, freelancer 200, admin 200, client on admin 403'
}
Test-Case 'SMK-87' 'admin-search' {
  $e1 = Invoke-Api GET "/api/v1/admin/search?q=$([uri]::EscapeDataString($clientEmail))" -Token $adminToken
  $short = Invoke-Api GET '/api/v1/admin/search?q=a' -Token $adminToken
  $deny = Invoke-Api GET '/api/v1/admin/search?q=smoke' -Token $clientToken
  if ($e1.Status -ne 200) { Fail "email search got $($e1.Status) $($e1.Text)" }
  if ($e1.Text -notmatch [regex]::Escape($clientEmail.Split('@')[0])) { Fail 'search by email did not find the smoke client' }
  if ($short.Status -ne 400 -or $deny.Status -ne 403) { Fail "short q $($short.Status), client $($deny.Status)" }
  'email found, 1-char q 400, client 403'
}
Test-Case 'SMK-88' 'admin-queue-filters' {
  $a = Invoke-Api GET '/api/v1/admin/queue?status=SUBMITTED&pageSize=5' -Token $adminToken
  $b = Invoke-Api GET '/api/v1/admin/queue?status=COMPLETED' -Token $adminToken
  $c = Invoke-Api GET '/api/v1/admin/clients?q=smoke&pageSize=5' -Token $adminToken
  if ($a.Status -ne 200 -or $b.Status -ne 400 -or $c.Status -ne 200) { Fail "status filter $($a.Status), invalid status $($b.Status), clients q $($c.Status)" }
  'status filter 200, invalid status 400, clients search 200'
}
Test-Case 'SMK-89' 'hub-negotiate' {
  $anon = Invoke-WebRequest "$ApiUrl/hubs/realtime/negotiate?negotiateVersion=1" -Method Post -SkipHttpErrorCheck -TimeoutSec 15
  $ok = Invoke-WebRequest "$ApiUrl/hubs/realtime/negotiate?negotiateVersion=1&access_token=$clientToken" -Method Post -SkipHttpErrorCheck -TimeoutSec 15
  if ($anon.StatusCode -ne 401) { Fail "anonymous negotiate got $($anon.StatusCode)" }
  if ($ok.StatusCode -ne 200 -or $ok.Content -notmatch 'connectionToken|connectionId') { Fail "negotiate got $($ok.StatusCode)" }
  'anonymous 401, with token 200 + connection id'
}
Add-Smoke 'SMK-20' 'cleanup' 'SKIP' 'fixed qa-smoke-* accounts are reused; no clean-up command for arbitrary users (listed in the run file)'

# --- web ---------------------------------------------------------------------------------------------------------
Test-Case 'SMK-30' 'web-index-rtl' {
  $r = Invoke-WebRequest "$WebUrl/" -SkipHttpErrorCheck -TimeoutSec 15
  if ($r.StatusCode -ne 200) { Fail "web got $($r.StatusCode)" }
  $bad = @()
  if ($r.Content -notmatch '<html[^>]*\blang="ar"') { $bad += 'lang is not ar' }
  if ($r.Content -notmatch '<html[^>]*\bdir="rtl"') { $bad += 'dir is not rtl' }
  if ($r.Content -notmatch '<title>\s*Masar\s*</title>') { $bad += 'title is not Masar' }
  if ($bad) { Fail ($bad -join '; ') } else { 'lang="ar" dir="rtl", title Masar' }
}
Test-Case 'SMK-37' 'web-guard-anon' {
  # The guard runs in the browser: the host must serve the SPA for a protected route (the redirect itself is manual).
  $r = Invoke-WebRequest "$WebUrl/client" -SkipHttpErrorCheck -TimeoutSec 15
  if ($r.StatusCode -eq 200 -and $r.Content -match '<div id="root"') { 'SPA served for /client (redirect to sign-in is client-side: manual check)' } else { Fail "got $($r.StatusCode)" }
}
Test-Case 'SMK-72' 'web-b2-projects-route' {
  # B2 marker: the entry bundle lists the lazy chunks of the project pages (ProjectsListPage, WizardPage, ProjectDetailPage).
  $r = Invoke-WebRequest "$WebUrl/client/projects" -SkipHttpErrorCheck -TimeoutSec 15
  if ($r.StatusCode -ne 200 -or $r.Content -notmatch '<div id="root"') { Fail "SPA not served for /client/projects: $($r.StatusCode)" }
  $m = [regex]::Match($r.Content, 'src="(/assets/[^"]+\.js)"')
  if (-not $m.Success) { Fail 'no entry script in index.html' }
  $js = Invoke-WebRequest "$WebUrl$($m.Groups[1].Value)" -SkipHttpErrorCheck -TimeoutSec 30
  $bad = @('ProjectsListPage', 'WizardPage', 'ProjectDetailPage') | Where-Object { $js.Content -notmatch $_ }
  if ($js.StatusCode -eq 200 -and -not $bad) { "SPA served, bundle $($m.Groups[1].Value) has the B2 project pages" } else { Fail "bundle $($js.StatusCode), missing: $($bad -join ', ')" }
}
if ($SkipWebTest) {
  foreach ($id in 'SMK-31', 'SMK-32', 'SMK-33') { Add-Smoke $id 'web-signin' 'SKIP' '-SkipWebTest' }
} elseif (-not (Get-Command npm -ErrorAction SilentlyContinue)) {
  foreach ($id in 'SMK-31', 'SMK-32', 'SMK-33') { Add-Smoke $id 'web-signin' 'SKIP' "npm not on PATH; run: cd src/web; npm run verify:signin -- $WebUrl" }
} else {
  # verify:signin resets the admin password itself and registers its own test client; it runs last for that reason.
  Write-Host "`n>> npm run verify:signin -- $WebUrl (live Vitest, 4 sign-ins)" -ForegroundColor Cyan
  $saved = @{}; $vars = @{ DSR_SECRETS_ID = $e.SecretsId; VERIFY_CLIENT_EMAIL = 'qa-smoke-web@dsr.local'; VERIFY_OUTBOX = $OutboxDir }
  if ($flReady) { $vars['VERIFY_FREELANCER_EMAIL'] = $flEmail; $vars['VERIFY_FREELANCER_PASSWORD'] = $flPw }
  foreach ($k in $vars.Keys) { $saved[$k] = [Environment]::GetEnvironmentVariable($k); [Environment]::SetEnvironmentVariable($k, $vars[$k]) }
  Push-Location $WebDir
  try { $npmOut = & npm run verify:signin -- $WebUrl 2>&1 | Out-String; $npmExit = $LASTEXITCODE } finally { Pop-Location; foreach ($k in $saved.Keys) { [Environment]::SetEnvironmentVariable($k, $saved[$k]) } }
  Write-Host $npmOut   # verify:signin prints no passwords or tokens
  $tests = [ordered]@{
    'SMK-31' = @{ Step = 'web-signin-en'; Pat = 'client en dir=ltr' }
    'SMK-32' = @{ Step = 'web-signin-admin'; Pat = 'admin (ar dir=rtl|en dir=ltr)' }
    'SMK-33' = @{ Step = 'web-signin-client'; Pat = 'client (ar dir=rtl|en dir=ltr)' }
  }
  $expectedTests = if ($flReady) { 6 } else { 4 }
  $allPassed = ($npmExit -eq 0 -and $npmOut -match "Tests\s+$expectedTests passed \($expectedTests\)")
  foreach ($id in $tests.Keys) {
    $t = $tests[$id]
    $hits = [regex]::Matches($npmOut, "LIVE $($t.Pat) -> [^\r\n]*") | ForEach-Object { $_.Value.Trim() -replace '\s+\d+ms$', '' }
    $need = if ($id -eq 'SMK-31') { 1 } else { 2 }
    if ($allPassed -and @($hits).Count -ge $need) { Add-Smoke $id $t.Step 'PASS' ((@($hits) | Select-Object -Unique) -join '; ') }
    else { Add-Smoke $id $t.Step 'FAIL' "verify:signin exit $npmExit; $(@($hits).Count) of $need expected checks passed" }
  }
  if (-not $flReady) { Add-Smoke 'SMK-34' 'web-signin-freelancer' 'SKIP' 'no freelancer (SMK-11 failed)' }
  else {
    $hits = [regex]::Matches($npmOut, 'LIVE freelancer (ar dir=rtl|en dir=ltr) -> [^\r\n]*') | ForEach-Object { $_.Value.Trim() -replace '\s+\d+ms$', '' }
    if ($allPassed -and @($hits).Count -ge 2) { Add-Smoke 'SMK-34' 'web-signin-freelancer' 'PASS' ((@($hits) | Select-Object -Unique) -join '; ') }
    else { Add-Smoke 'SMK-34' 'web-signin-freelancer' 'FAIL' "verify:signin exit $npmExit; $(@($hits).Count) of 2 expected checks passed" }
  }
}
if ($SkipWebTest -or -not (Get-Command npm -ErrorAction SilentlyContinue)) { Add-Smoke 'SMK-34' 'web-signin-freelancer' 'SKIP' 'web sign-in test not run' }
foreach ($id in 'SMK-35', 'SMK-36', 'SMK-38', 'SMK-39', 'SMK-40', 'SMK-41') { Add-Smoke $id 'manual' 'SKIP' 'manual case (browser)' }
Add-Smoke 'SMK-42' 'other-browsers' 'SKIP' 'client runs it'
Add-Smoke 'SMK-50..62' 'mobile' 'SKIP' 'manual, by the client (Flutter not installed here)'

# --- summary -----------------------------------------------------------------------------------------------------
$sorted = $results | Sort-Object Id, @{ Expression = { $_.Step } }
Write-Host "`n==== B0 smoke summary ($Environment) ====" -ForegroundColor Cyan
$sorted | Format-Table Id, Step, Status, Detail -AutoSize -Wrap | Out-String | Write-Host
$pass = @($results | Where-Object Status -eq 'PASS').Count
$fail = @($results | Where-Object Status -eq 'FAIL').Count
$skip = @($results | Where-Object Status -eq 'SKIP').Count
Write-Host "PASS $pass   FAIL $fail   SKIP $skip" -ForegroundColor $(if ($fail) { 'Red' } else { 'Green' })

try {
  New-Item -ItemType Directory -Force -Path $LogDir | Out-Null
  $file = Join-Path $LogDir ("{0}-{1}.md" -f (Get-Date -Format 'yyyy-MM-dd'), $Environment)
  $lines = @("# B0 smoke run: $Environment ($(Get-Date -Format 'yyyy-MM-dd HH:mm'))", '', "API $ApiUrl, web $WebUrl. PASS $pass, FAIL $fail, SKIP $skip. No tokens or passwords are recorded.", '',
    '| ID | Step | Status | Detail |', '|---|---|---|---|')
  foreach ($r in $sorted) { $lines += "| $($r.Id) | $($r.Step) | $($r.Status) | $(($r.Detail -replace '\|', '/') -replace '\r?\n', ' ') |" }
  Set-Content -Path $file -Value $lines -Encoding utf8
  Write-Host "run file: $file"
} catch { Write-Host "could not write the run file: $($_.Exception.Message)" -ForegroundColor Yellow }
if ($fail -gt 0) { exit 1 } else { exit 0 }
