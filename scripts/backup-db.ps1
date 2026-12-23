<#
.SYNOPSIS  Backs up an environment's database with pg_dump (custom format, compressed) and prunes old dumps.
           Connects as the environment's migrator login with --role dsr_owner (owner of every object), password
           from the user-secrets passed through PGPASSWORD for the child process only. Owner: Tech Lead.
.EXAMPLE   pwsh scripts/backup-db.ps1 -Environment staging
           pwsh scripts/backup-db.ps1 -Environment staging -KeepDays 30 -KeepMin 5
.NOTES     Local staging retention: dumps older than 14 days are deleted, the newest 3 are always kept.
           Dumps go to <root>\backups (outside the repo). Schedule: run by hand before every staging deploy, or with
           Windows Task Scheduler (daily). Cloud policy: docs/operations/environments.md (applies when the cloud is chosen).
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)][ValidateSet('dev', 'staging')][string]$Environment,
  [int]$KeepDays = 14, [int]$KeepMin = 3, [string]$OutDir
)
. (Join-Path $PSScriptRoot '_env.ps1')
$e = Get-DsrEnvironment $Environment
if (-not $OutDir) { $OutDir = Join-Path $e.Root 'backups' }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$s = Get-DsrSecrets $e
if (-not $s.ContainsKey('ConnectionStrings:Migrator')) { Write-Host "no Migrator connection string for $Environment" -ForegroundColor Red; exit 1 }
$cs = @{}
foreach ($part in $s['ConnectionStrings:Migrator'].Split(';', [StringSplitOptions]::RemoveEmptyEntries)) {
  $kv = $part.Split('=', 2); $cs[$kv[0].Trim().ToLowerInvariant()] = $kv[1]
}
$file = Join-Path $OutDir ('{0}-{1:yyyyMMdd-HHmmss}.dump' -f $e.Database, (Get-Date))
$pgDump = Get-PgTool 'pg_dump'

Write-Step "[$Environment] pg_dump $($e.Database) -> $file"
$env:PGPASSWORD = $cs['password']
try {
  & $pgDump -h $cs['host'] -p $cs['port'] -U $cs['username'] -d $e.Database --role=dsr_owner -Fc -Z 6 -f $file
  if ($LASTEXITCODE -ne 0) { Write-Host 'pg_dump failed' -ForegroundColor Red; exit 1 }
} finally { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }
$size = (Get-Item $file).Length
Write-Host ("backup written: {0} ({1:N0} bytes)" -f $file, $size) -ForegroundColor Green

Write-Step "[$Environment] retention: keep $KeepDays days, at least $KeepMin dumps"
$dumps = Get-ChildItem $OutDir -Filter "$($e.Database)-*.dump" | Sort-Object LastWriteTime -Descending
$old = $dumps | Select-Object -Skip $KeepMin | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$KeepDays) }
foreach ($d in $old) { Remove-Item $d.FullName -Force; Write-Host "deleted $($d.Name)" }
Write-Host "$(@($dumps).Count - @($old).Count) dump(s) kept in $OutDir"
