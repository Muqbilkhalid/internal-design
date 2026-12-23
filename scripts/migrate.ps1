<#
.SYNOPSIS  Prepares and migrates an environment's database through Platform.DbTool (no psql, no Docker).
           Creates the database and its secrets store when missing, applies pending migrations, verifies the
           schema and makes sure a JWT signing key exists. Owner: Tech Lead.
.EXAMPLE   pwsh scripts/migrate.ps1 -Environment staging -BootstrapAdmin
           pwsh scripts/migrate.ps1 -Environment dev
.NOTES     -BootstrapAdmin creates admin@dsr.local when missing, with a random password that is never shown;
           set one with: DSR_NEW_PASSWORD=<pw> + DbTool set-password --email admin@dsr.local (DSR_SECRETS_ID for staging).
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)][ValidateSet('dev', 'staging')][string]$Environment,
  [switch]$BootstrapAdmin,
  [string]$AdminEmail = 'admin@dsr.local'
)
. (Join-Path $PSScriptRoot '_env.ps1')
$e = Get-DsrEnvironment $Environment

Write-Step "[$Environment] database $($e.Database)"
$secrets = Get-DsrSecrets $e
if (-not $secrets.ContainsKey('ConnectionStrings:Migrator')) {
  Write-Host "no connection strings for $Environment yet: running setup"
  if ((Invoke-DbTool $e @('setup', $e.Database)) -ne 0) { exit 1 }
}

Write-Step "[$Environment] migrate"
if ((Invoke-DbTool $e @('migrate')) -ne 0) { exit 1 }
Write-Step "[$Environment] verify"
if ((Invoke-DbTool $e @('verify')) -ne 0) { exit 1 }
Write-Step "[$Environment] JWT signing key"
if ((Invoke-DbTool $e @('gen-jwt-key')) -ne 0) { exit 1 }

if ($BootstrapAdmin) {
  Write-Step "[$Environment] bootstrap admin $AdminEmail"
  $pw = 'Bs!' + [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(12)) + 'aZ9'
  if ((Invoke-DbTool $e @('bootstrap-admin', '--email', $AdminEmail) @{ DSR_BOOTSTRAP_ADMIN_PASSWORD = $pw }) -ne 0) { exit 1 }
}
Write-Host "`n[$Environment] database ready." -ForegroundColor Green
