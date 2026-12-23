<#
.SYNOPSIS  Restores a pg_dump file (from backup-db.ps1) into a database on the local server.
           Creates the target database (UTF-8, ICU 'und', owner dsr_owner) as the admin login claudelocal_admin
           (password from PG_ADMIN_PASSWORD or pgpass.conf), then runs pg_restore as the environment's migrator with
           --role dsr_owner. Owner: Tech Lead.
.EXAMPLE   pwsh scripts/restore-db.ps1 -Environment staging -File <dump> -TargetDatabase dsr_restore_check   # test restore
           pwsh scripts/restore-db.ps1 -Environment staging -File <dump> -TargetDatabase dsr_staging -Force   # replace staging
           pwsh scripts/restore-db.ps1 -Environment staging -DropTarget -TargetDatabase dsr_restore_check      # clean up
.NOTES     Replacing the live staging database: stop the API first (deploy-api.ps1 -Stop), restore with -Force, then
           deploy-api.ps1 -StartOnly. -Force drops an existing target database.
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)][ValidateSet('dev', 'staging')][string]$Environment,
  [Parameter(Mandatory)][ValidatePattern('^[a-z][a-z0-9_]*$')][string]$TargetDatabase,
  [string]$File, [switch]$Force, [switch]$DropTarget
)
. (Join-Path $PSScriptRoot '_env.ps1')
$e = Get-DsrEnvironment $Environment
$psql = Get-PgTool 'psql'
$admin = @('-h', 'localhost', '-p', '5432', '-U', 'claudelocal_admin', '-d', 'postgres', '-v', 'ON_ERROR_STOP=1', '-q', '-w')

function Invoke-Admin([string[]]$Commands) {
  $cmdArgs = foreach ($c in $Commands) { '-c'; $c }
  & $psql @admin @cmdArgs
  if ($LASTEXITCODE -ne 0) { throw "psql failed: $($Commands -join ' | ')" }
}

$exists = (& $psql @admin -t -A -c "select 1 from pg_database where datname = '$TargetDatabase'") -eq '1'
if ($exists -and ($Force -or $DropTarget)) {
  Write-Step "drop database $TargetDatabase"
  # Separate -c commands: DROP DATABASE cannot run inside the implicit transaction of a multi-statement string.
  Invoke-Admin @('SET ROLE dsr_owner', "DROP DATABASE `"$TargetDatabase`" WITH (FORCE)")
  $exists = $false
}
if ($DropTarget) { Write-Host "dropped $TargetDatabase"; exit 0 }
if ($exists) { Write-Host "$TargetDatabase exists; use -Force to replace it" -ForegroundColor Red; exit 1 }
if (-not $File -or -not (Test-Path $File)) { Write-Host 'give an existing dump with -File' -ForegroundColor Red; exit 1 }

Write-Step "create database $TargetDatabase"
Invoke-Admin @("CREATE DATABASE `"$TargetDatabase`" OWNER dsr_owner ENCODING 'UTF8' LOCALE_PROVIDER icu ICU_LOCALE 'und' TEMPLATE template0")
# Database privileges belong to the owner: act as dsr_owner (the admin holds SET on it, not INHERIT).
Invoke-Admin @('SET ROLE dsr_owner', "REVOKE ALL ON DATABASE `"$TargetDatabase`" FROM PUBLIC",
  "GRANT CONNECT ON DATABASE `"$TargetDatabase`" TO dsr_app, dsr_retention, dsr_migrator, claudelocal_admin")

$s = Get-DsrSecrets $e
$cs = @{}
foreach ($part in $s['ConnectionStrings:Migrator'].Split(';', [StringSplitOptions]::RemoveEmptyEntries)) {
  $kv = $part.Split('=', 2); $cs[$kv[0].Trim().ToLowerInvariant()] = $kv[1]
}
Write-Step "pg_restore $File -> $TargetDatabase"
$env:PGPASSWORD = $cs['password']
try {
  & (Get-PgTool 'pg_restore') -h $cs['host'] -p $cs['port'] -U $cs['username'] -d $TargetDatabase --role=dsr_owner --exit-on-error $File
  if ($LASTEXITCODE -ne 0) { Write-Host 'pg_restore failed' -ForegroundColor Red; exit 1 }
} finally { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }

$q = "select 'app tables=' || (select count(*) from pg_tables where schemaname='app') || ', catalog_services=' || (select count(*) from app.catalog_services) || ', users=' || (select count(*) from app.users)"
Write-Host "restored; check: $(& $psql @($admin[0..5]) -d $TargetDatabase -q -t -A -w -c "SET ROLE dsr_owner; $q" 2>&1)" -ForegroundColor Green
