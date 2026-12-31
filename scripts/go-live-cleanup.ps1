<#
.SYNOPSIS  Removes all QA / test data from a database before go-live (runs infra/db/go-live-cleanup.sql in one
           transaction) and lists the uploaded files (storage keys) that must be deleted from the storage.
           Connects as the environment's migrator login with SET ROLE dsr_owner; the password comes from the
           user-secrets and is passed through PGPASSWORD for the child process only. Owner: DBA.
.EXAMPLE   pwsh scripts/go-live-cleanup.ps1 -Database dsr_cleanup_trial -DryRun          # counts only, rolls back
           pwsh scripts/go-live-cleanup.ps1 -Database dsr_cleanup_trial -BackupTaken      # real run on a copy
           pwsh scripts/go-live-cleanup.ps1 -Database dsr_prod -BackupTaken -UploadsRoot D:\data\uploads -DeleteFiles
.NOTES     Real run: take a backup first (scripts/backup-db.ps1 or the cloud snapshot) and confirm it with -BackupTaken.
           The environment's live database (dsr_staging) is refused for a real run unless -AllowLive is given.
           Stop the API and the Worker first. Storage keys go to -KeysFile (default: <database>-qa-files-<time>.txt in
           the temp folder); with -UploadsRoot they are matched to files on disk, and -DeleteFiles removes them.
           Cloud object storage: delete the keys of the list with the provider's tool.
           Covered QA prefixes (all through the e-mail/name rule ^qa- in the SQL): qa-smoke-*, qa-p3m1/m6/m7-*,
           qa-p5m3/m5/m6-*, qa-p6m5/m6-*, qa-p7m7-*, qa-p8m3/m4-*, qa-p8m6-* (UAT dry run),
           qa-p11m3-* (p11 M3 browser checks: clients plain/attempts/locked + test admins qa-p11m3-admin-*). uat-*@dsr.local accounts are
           NOT matched yet: add them when the client confirms the cleanup rule (after the UAT round).
           qa-p9m1-* (p9 M1 push checks, 2026-12-26): staging PROJECTS titled "qa-p9m1-t8 push check *", owned by a
           uat-* client, so they are removed only together with the uat-* accounts (same pending rule).
           p8 M6 real social sign-in (2026-12-27): the google_signin / Apple tests create a staging client with the
           client's own Google/Apple email (NOT matched by ^qa-). The first real run records its user id in
           docs/testing/runs/mobile-2026-12-27.md; delete that account by id (or through DELETE /me in the app) before go-live.
           Created: ONE staging client, 2026-12-27 10:55 server time, GOOGLE login (real Google sign-in test on
           Pixel_Test). The Apple run (12:20) created no new account: its APPLE login was most likely linked to that
           same client, so deleting that one client removes both.
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)][ValidatePattern('^[a-z][a-z0-9_]*$')][string]$Database,
  [ValidateSet('dev', 'staging')][string]$Environment = 'staging',
  [switch]$DryRun, [switch]$BackupTaken, [switch]$AllowLive,
  [string]$KeysFile, [string]$UploadsRoot, [switch]$DeleteFiles,
  [switch]$NoCounterReset
)
. (Join-Path $PSScriptRoot '_env.ps1')
$e = Get-DsrEnvironment $Environment
$sql = Join-Path $RepoRoot 'infra/db/go-live-cleanup.sql'
if (-not (Test-Path $sql)) { Write-Host "missing $sql" -ForegroundColor Red; exit 1 }
if (-not $DryRun) {
  if (-not $BackupTaken) { Write-Host 'real run needs a fresh backup: take it, then add -BackupTaken (or use -DryRun)' -ForegroundColor Red; exit 1 }
  if ($Database -eq $e.Database -and -not $AllowLive) { Write-Host "$Database is the live $Environment database: add -AllowLive if you really mean it" -ForegroundColor Red; exit 1 }
}
if (-not $KeysFile) { $KeysFile = Join-Path ([IO.Path]::GetTempPath()) ('{0}-qa-files-{1:yyyyMMdd-HHmmss}.txt' -f $Database, (Get-Date)) }

$s = Get-DsrSecrets $e
if (-not $s.ContainsKey('ConnectionStrings:Migrator')) { Write-Host "no Migrator connection string for $Environment" -ForegroundColor Red; exit 1 }
$cs = @{}
foreach ($part in $s['ConnectionStrings:Migrator'].Split(';', [StringSplitOptions]::RemoveEmptyEntries)) {
  $kv = $part.Split('=', 2); $cs[$kv[0].Trim().ToLowerInvariant()] = $kv[1]
}
$psql = Get-PgTool 'psql'
$mode = if ($DryRun) { 'DRY RUN (rolls back)' } else { 'REAL RUN (commits)' }
Write-Step "go-live cleanup on $Database - $mode"
$sw = [Diagnostics.Stopwatch]::StartNew()
$env:PGPASSWORD = $cs['password']
try {
  & $psql -h $cs['host'] -p $cs['port'] -U $cs['username'] -d $Database -X -q -w `
    -v ON_ERROR_STOP=1 -v dry_run=$(if ($DryRun) { 1 } else { 0 }) -v reset_counters=$(if ($NoCounterReset) { 0 } else { 1 }) `
    -v "keys_file=$KeysFile" -f $sql
  if ($LASTEXITCODE -ne 0) { Write-Host 'cleanup failed: the transaction was rolled back, nothing changed' -ForegroundColor Red; exit 1 }
} finally { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }
$sw.Stop()
Write-Host ('SQL finished in {0:N1} s' -f $sw.Elapsed.TotalSeconds) -ForegroundColor Green

$keys = if (Test-Path $KeysFile) { @(Get-Content $KeysFile | Where-Object { $_.Trim() }) } else { @() }
Write-Step "uploaded files of the QA data: $($keys.Count) storage key(s), list in $KeysFile"
if ($UploadsRoot) {
  $found = @($keys | ForEach-Object { Join-Path $UploadsRoot $_ } | Where-Object { Test-Path -LiteralPath $_ })
  Write-Host "$($found.Count) of $($keys.Count) exist under $UploadsRoot"
  if ($DeleteFiles -and -not $DryRun) {
    $found | ForEach-Object { Remove-Item -LiteralPath $_ -Force }
    Write-Host "deleted $($found.Count) file(s)" -ForegroundColor Green
  } elseif ($DeleteFiles) { Write-Host 'dry run: no file deleted' }
} elseif ($keys.Count) { Write-Host 'give -UploadsRoot to match them to files on disk (cloud storage: delete the keys with the provider tool)' }
