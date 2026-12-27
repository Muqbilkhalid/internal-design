# p8 M6 t1: seeds the UAT demo accounts and projects on LOCAL STAGING (http://localhost:5300) through the API.
# Re-runnable: existing accounts are kept, missing ones are created, projects are created only if uat-client-ar has none.
# Passwords are generated here and written ONLY to %LOCALAPPDATA%\dsr\uat\uat-accounts.md (outside the repo). Nothing secret is printed.
# Usage: pwsh scripts/uat-seed.ps1 [-ResetPasswords] [-ResetProjects]
#   -ResetProjects: deletes uat-client-ar drafts, cancels its active services (as uat-admin), then creates the 3 demo projects again
#   optional env QA_ADMIN_PASSWORD = password of admin@dsr.local (otherwise it is reset through DbTool, staging secrets id)
param([switch]$ResetPasswords, [switch]$ResetProjects)
$ErrorActionPreference = 'Stop'
$Api = 'http://localhost:5300'
$BootAdmin = if ($env:QA_ADMIN_EMAIL) { $env:QA_ADMIN_EMAIL } else { 'admin@dsr.local' }
$Outbox = Join-Path $env:LOCALAPPDATA 'Platform\dev-outbox'
$Dir = Join-Path $env:LOCALAPPDATA 'dsr\uat'
$File = Join-Path $Dir 'uat-accounts.md'
$Root = Split-Path $PSScriptRoot -Parent
$Consent = @{ acceptTerms = $true; acceptPrivacy = $true; termsVersion = '1.0'; privacyVersion = '1.0' }

$Accounts = @(
  @{ email = 'uat-admin@dsr.local';       role = 'Admin';                               lang = 'EN'; name = 'UAT Admin' },
  @{ email = 'uat-client-ar@dsr.local';   role = 'Client';                              lang = 'AR'; name = 'عميل تجريبي' },
  @{ email = 'uat-client-en@dsr.local';   role = 'Client';                              lang = 'EN'; name = 'UAT Client EN' },
  @{ email = 'uat-designer@dsr.local';    role = 'Freelancer (Designer + Implementer)'; lang = 'AR'; name = 'UAT Designer' },
  @{ email = 'uat-implementer@dsr.local'; role = 'Freelancer (Implementer)';            lang = 'EN'; name = 'UAT Implementer' }
)
function New-Pw { $b = New-Object byte[] 12; [Security.Cryptography.RandomNumberGenerator]::Fill($b); 'Uat!' + ([Convert]::ToBase64String($b) -replace '\+', 'x' -replace '/', 'y' -replace '=', '') + 'aZ9' }
function New-Mobile { '+9665' + (Get-Random -Minimum 10000000 -Maximum 99999999) }

function Invoke-Api([string]$Method, [string]$Path, $Token, $Json) {
  $h = @{}; if ($Token) { $h['Authorization'] = "Bearer $Token" }
  $p = @{ Uri = "$Api$Path"; Method = $Method; Headers = $h; SkipHttpErrorCheck = $true; UseBasicParsing = $true }
  if ($null -ne $Json) { $p['Body'] = [Text.Encoding]::UTF8.GetBytes(($Json | ConvertTo-Json -Depth 8 -Compress)); $p['ContentType'] = 'application/json; charset=utf-8' }
  $r = Invoke-WebRequest @p
  $body = $null; try { $body = $r.Content | ConvertFrom-Json -Depth 20 } catch { }
  [pscustomobject]@{ Status = [int]$r.StatusCode; Body = $body; Text = [string]$r.Content }
}
function Get-OutboxMail([string]$To, [string]$Template, [datetime]$Since) {
  $dir = Join-Path $Outbox 'email'
  for ($i = 0; $i -lt 40; $i++) {
    if (Test-Path $dir) {
      $files = Get-ChildItem $dir -Filter "*-$To.json" | Where-Object { $_.LastWriteTime -ge $Since } | Sort-Object Name -Descending
      foreach ($f in $files) {
        $m = (Get-Content $f.FullName -Raw -Encoding UTF8).TrimStart([char]0xFEFF) | ConvertFrom-Json
        $t = if ($m.Template) { $m.Template } else { $m.template }
        if ($t -eq $Template) { return $(if ($m.Data) { $m.Data } else { $m.data }) }
      }
    }
    Start-Sleep -Milliseconds 400
  }
  return $null
}
function Set-PasswordWithTool([string]$Email, [string]$Password) {
  $env:DSR_SECRETS_ID = 'dsr-platform-api-staging'; $env:DSR_NEW_PASSWORD = $Password
  $out = & dotnet run --project (Join-Path $Root 'src\api\tools\Platform.DbTool') -- set-password --email $Email 2>&1 | Out-String
  Remove-Item Env:\DSR_NEW_PASSWORD
  if ($out -notmatch 'Password updated') { throw "DbTool set-password failed for $Email" }
}
function Read-Passwords {
  $m = @{}
  if (Test-Path $File) { foreach ($l in Get-Content $File -Encoding UTF8) { $c = $l.Split('|') | ForEach-Object { $_.Trim() }; if ($c.Count -gt 4 -and $c[1].StartsWith('uat-')) { $m[$c[1]] = $c[2] } } }
  $m
}
function Write-Passwords($Pws) {
  New-Item -ItemType Directory -Force $Dir | Out-Null
  $rows = ($Accounts | ForEach-Object { "| $($_.email) | $($Pws[$_.email]) | $($_.role) | $($_.lang) |" }) -join "`n"
  $txt = "# UAT accounts (local staging) - SECRET, never copy into the repo or docs`n`nWeb: http://localhost:5301  -  API: http://localhost:5300`nAdmin sign-in asks for an email code: open the newest file in %LOCALAPPDATA%\Platform\dev-outbox\email (see docs/testing/uat/01-setup.md).`n`n| Email | Password | Role | Language |`n|---|---|---|---|`n$rows`n"
  [IO.File]::WriteAllText($File, $txt, (New-Object Text.UTF8Encoding($false)))
}
function Get-Token([string]$Email, [string]$Password) {
  $since = (Get-Date).AddSeconds(-2)
  $r = Invoke-Api POST '/api/v1/auth/login/email' $null @{ email = $Email; password = $Password; clientType = 'web' }
  if ($r.Status -ne 200) { return $null }
  if ($r.Body.mfaRequired) {
    $d = Get-OutboxMail $Email 'admin-mfa' $since
    if (-not $d) { throw "no admin-mfa mail for $Email" }
    $v = Invoke-Api POST '/api/v1/auth/mfa/verify' $null @{ mfaToken = $r.Body.mfaToken; code = $d.code }
    if ($v.Status -eq 200) { return $v.Body.accessToken } else { return $null }
  }
  $r.Body.accessToken
}

$live = Invoke-Api GET '/health/live' $null $null
if ($live.Status -ne 200) { Write-Error 'Staging API not reachable on :5300.'; exit 2 }

$pws = Read-Passwords
$exists = @{}
foreach ($a in $Accounts) { $exists[$a.email] = ($pws.ContainsKey($a.email) -and $pws[$a.email] -and [bool](Get-Token $a.email $pws[$a.email])) }

# ---- admin ----
$ua = $Accounts[0]
$adm = if ($exists[$ua.email]) { Get-Token $ua.email $pws[$ua.email] } else { $null }
if (-not $adm) {
  $bp = $env:QA_ADMIN_PASSWORD
  if (-not $bp) { $bp = New-Pw; Set-PasswordWithTool $BootAdmin $bp }
  $boot = Get-Token $BootAdmin $bp
  if (-not $boot) { throw 'bootstrap admin sign-in failed' }
  $since = (Get-Date).AddSeconds(-2)
  $inv = Invoke-Api POST '/api/v1/admin/admins' $boot @{ fullName = $ua.name; email = $ua.email; mobile = (New-Mobile); preferredLanguage = 'EN' }
  if ($inv.Status -eq 201) {
    $d = Get-OutboxMail $ua.email 'invitation' $since
    if (-not $d) { throw 'no invitation mail for uat-admin' }
    $p = New-Pw
    $a = Invoke-Api POST '/api/v1/auth/invitations/accept' $null (@{ token = $d.token; password = $p; clientType = 'web' } + $Consent)
    if ($a.Status -ne 200) { throw "admin invitation accept $($a.Status)" }
    $pws[$ua.email] = $p
  } elseif ($inv.Status -eq 409) { $pws[$ua.email] = New-Pw; Set-PasswordWithTool $ua.email $pws[$ua.email] }
  else { throw "invite admin $($inv.Status) $($inv.Text)" }
  Write-Passwords $pws
  $adm = Get-Token $ua.email $pws[$ua.email]
  if (-not $adm) { throw 'uat-admin sign-in failed' }
  Write-Host 'uat-admin ready'
}

# ---- clean data: deactivate QA-created catalog services and lookups (audited admin API; nothing is deleted) ----
$qaOff = 0
$qaList = Invoke-Api GET '/api/v1/admin/catalog/services?active=true&pageSize=100' $adm $null
if ($qaList.Status -ne 200) { Write-Warning "admin catalog list $($qaList.Status) $($qaList.Text)" }
$qaSvc = $qaList.Body.items
foreach ($s in @($qaSvc | Where-Object { $_.nameEn -match '^QA[ _-]' -or $_.nameAr -match '^QA[ _-]' })) {
  if ((Invoke-Api POST "/api/v1/admin/catalog/services/$($s.id)/stop" $adm $null).Status -lt 300) { $qaOff++ }
}
foreach ($lt in 'cities', 'property-types', 'styles', 'space-types') {
  $vals = (Invoke-Api GET "/api/v1/admin/lookups/$lt`?active=true&pageSize=100" $adm $null).Body.items
  foreach ($v in @($vals | Where-Object { $_.nameEn -match '^QA[ _-]' -or $_.nameAr -match '^QA[ _-]' })) {
    if ((Invoke-Api POST "/api/v1/admin/lookups/$lt/$($v.id)/deactivate" $adm $null).Status -lt 300) { $qaOff++ }
  }
}
Write-Host "QA catalog/lookup entries deactivated this run: $qaOff"

# ---- lookups ----
# only the 16 real services and real cities (staging also holds QA-created ones)
$cat = @((Invoke-Api GET '/api/v1/catalog/services' $null $null).Body | Where-Object { $_.code -match '^[DI]-\d{2}$' })
$cities = @((Invoke-Api GET '/api/v1/lookups/cities' $null $null).Body | Where-Object { $_.nameEn -notmatch '^QA[ _-]' })
$ptypes = (Invoke-Api GET '/api/v1/lookups/property-types' $null $null).Body
$designs = @($cat | Where-Object { "$($_.type)".ToLower() -eq 'design' })
$impls = @($cat | Where-Object { "$($_.type)".ToLower() -ne 'design' })

# ---- clients ----
foreach ($a in ($Accounts | Where-Object { $_.role -eq 'Client' })) {
  if ($exists[$a.email]) { continue }
  $password = New-Pw; $since = (Get-Date).AddSeconds(-2)
  $r = Invoke-Api POST '/api/v1/auth/register/email' $null (@{ fullName = $a.name; email = $a.email; password = $password; preferredLanguage = $a.lang; clientType = 'web'; marketingOptIn = $false } + $Consent)
  if ($r.Status -eq 409) { Set-PasswordWithTool $a.email $password } elseif ($r.Status -ne 201) { throw "register $($a.email): $($r.Status) $($r.Text)" }
  $pws[$a.email] = $password; Write-Passwords $pws
  $m = Get-OutboxMail $a.email 'email-verification' $since
  if ($m) { Invoke-Api POST '/api/v1/auth/verify-email' $null @{ email = $a.email; code = $m.code } | Out-Null }
  Write-Host "$($a.email) ready"
}

# ---- freelancers ----
$fl = @(
  @{ a = $Accounts[3]; roles = @('Designer', 'Implementer'); ids = @($cat | ForEach-Object { $_.id }) },
  @{ a = $Accounts[4]; roles = @('Implementer'); ids = @($impls | ForEach-Object { $_.id }) }
)
foreach ($f in $fl) {
  $a = $f.a
  if ($exists[$a.email]) { continue }
  $since = (Get-Date).AddSeconds(-2); $password = New-Pw
  $c = Invoke-Api POST '/api/v1/admin/freelancers' $adm @{ fullName = $a.name; email = $a.email; mobile = (New-Mobile); preferredLanguage = $a.lang; cityIds = @($cities | Select-Object -First 2 | ForEach-Object { $_.id }); workRoles = $f.roles; serviceIds = $f.ids }
  if ($c.Status -eq 201) {
    $d = Get-OutboxMail $a.email 'invitation' $since
    if (-not $d) { throw "no invitation mail for $($a.email)" }
    $acc = Invoke-Api POST '/api/v1/auth/invitations/accept' $null (@{ token = $d.token; password = $password; clientType = 'web' } + $Consent)
    if ($acc.Status -ne 200) { throw "accept $($a.email): $($acc.Status) $($acc.Text)" }
  } elseif ($c.Status -eq 409) { Set-PasswordWithTool $a.email $password }
  else { throw "create $($a.email): $($c.Status) $($c.Text)" }
  $pws[$a.email] = $password; Write-Passwords $pws
  Write-Host "$($a.email) ready"
}

# keep the freelancers' cities/services real (first run used QA entries); idempotent
foreach ($f in $fl) {
  $a = $f.a
  $row = @((Invoke-Api GET "/api/v1/admin/freelancers?q=$($a.email)" $adm $null).Body.items | Where-Object { $_.email -eq $a.email })[0]
  if (-not $row) { continue }
  $det = (Invoke-Api GET "/api/v1/admin/freelancers/$($row.id)" $adm $null).Body
  $u = Invoke-Api PUT "/api/v1/admin/freelancers/$($row.id)" $adm @{ fullName = $det.fullName; email = $a.email; mobile = $det.mobile; preferredLanguage = $a.lang; bio = $det.bio; cityIds = @($cities | Select-Object -First 2 | ForEach-Object { $_.id }); workRoles = $f.roles; serviceIds = $f.ids }
  if ($u.Status -ge 300) { Write-Warning "freelancer update $($a.email): $($u.Status) $($u.Text)" }
}

if ($ResetPasswords) {
  foreach ($a in $Accounts) { if ($exists[$a.email]) { $pws[$a.email] = New-Pw; Set-PasswordWithTool $a.email $pws[$a.email] } }
  Write-Host 'passwords reset'
}
Write-Passwords $pws

# ---- demo projects for uat-client-ar ----
$ar = $Accounts[1]; $des = $Accounts[3]
$ct = Get-Token $ar.email $pws[$ar.email]; $ft = Get-Token $des.email $pws[$des.email]
if (-not $ct -or -not $ft) { throw 'client or designer sign-in failed' }
$list = (Invoke-Api GET '/api/v1/projects' $ct $null).Body
if ($ResetProjects -and $list.total -gt 0) {
  foreach ($pj in @($list.items)) {
    if ($pj.status -eq 'DRAFT') { Invoke-Api DELETE "/api/v1/projects/$($pj.id)" $ct $null | Out-Null; continue }
    if ($pj.status -in 'CANCELLED', 'COMPLETED') { continue }
    $full = (Invoke-Api GET "/api/v1/projects/$($pj.id)" $ct $null).Body
    foreach ($sv in @($full.services)) {
      $cx = Invoke-Api POST "/api/v1/services/$($sv.id)/actions/cancel" $adm @{ reason = 'UAT demo reset (seed script)'; linkedAction = 'cancel' }
      if ($cx.Status -ge 300 -and $cx.Status -ne 409) { Write-Warning "cancel $($sv.id): $($cx.Status) $($cx.Text)" }
    }
  }
  $list = (Invoke-Api GET '/api/v1/projects' $ct $null).Body
  $list = [pscustomobject]@{ total = @($list.items | Where-Object { $_.status -notin 'CANCELLED', 'COMPLETED' }).Count }
}
if ($list.total -gt 0) { Write-Host "uat-client-ar already has $($list.total) project(s): projects not re-created"; exit 0 }
$meDes = (Invoke-Api GET '/api/v1/me' $ft $null).Body

function New-DemoProject([string]$Title, [string]$Req, $Svcs, [bool]$Submit) {
  $p = Invoke-Api POST '/api/v1/projects' $ct @{ title = $Title; propertyTypeId = $ptypes[0].id; cityId = $cities[0].id; totalAreaM2 = 180; requirements = $Req; spaces = @(); styleIds = @() }
  if ($p.Status -ge 300) { throw "create project $($p.Status) $($p.Text)" }
  foreach ($s in $Svcs) { Invoke-Api POST "/api/v1/projects/$($p.Body.id)/services" $ct @{ catalogServiceId = $s.id; note = 'UAT demo' } | Out-Null }
  if ($Submit) { $s = Invoke-Api POST "/api/v1/projects/$($p.Body.id)/submit" $ct @{}; if ($s.Status -ge 300) { throw "submit $($s.Status) $($s.Text)" } }
  $full = (Invoke-Api GET "/api/v1/projects/$($p.Body.id)" $ct $null).Body
  @{ id = $p.Body.id; services = @($full.services) }
}
function Invoke-AssignAccept([string]$Sid) {
  $a = Invoke-Api POST "/api/v1/services/$Sid/actions/assign" $adm @{ freelancerId = $meDes.id; reason = 'UAT demo' }
  if ($a.Status -ge 300) { throw "assign $($a.Status) $($a.Text)" }
  $c = Invoke-Api POST "/api/v1/services/$Sid/actions/accept" $ft @{}
  if ($c.Status -ge 300) { throw "accept $($c.Status) $($c.Text)" }
}
$d0 = $designs[0]; $d1 = if ($designs.Count -gt 1) { $designs[1] } else { $d0 }; $d2 = if ($designs.Count -gt 2) { $designs[2] } else { $d0 }
# 1) DRAFT
New-DemoProject 'UAT 1 - مسودة: فيلا حي النرجس' 'مشروع تجريبي: مسودة لم تُرسل بعد' @($d0) $false | Out-Null
# 2) ACTIVE: one service in progress with uat-designer, one submitted and unassigned (admin queue)
$p2 = New-DemoProject 'UAT 2 - Active: Riyadh apartment' 'UAT demo: design in progress, one service waiting for assignment' @($d0, $d1) $true
Invoke-AssignAccept $p2.services[0].id
# 3) DELIVERED: waiting for the client's review
$p3 = New-DemoProject 'UAT 3 - تسليم بانتظار العميل: مجلس' 'مشروع تجريبي: التصميم سُلّم وينتظر مراجعة العميل' @($d2) $true
$s3 = $p3.services[0].id
Invoke-AssignAccept $s3
Invoke-Api POST "/api/v1/services/$s3/deliverables" $ft @{ url = 'https://example.com/uat-demo-design'; title = 'UAT demo design link' } | Out-Null
$dv = Invoke-Api POST "/api/v1/services/$s3/actions/deliver" $ft @{ note = 'UAT demo round 1' }
if ($dv.Status -ge 300) { throw "deliver $($dv.Status) $($dv.Text)" }
Write-Host '3 demo projects created'
