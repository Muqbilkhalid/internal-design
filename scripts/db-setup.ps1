<#
.SYNOPSIS  Thin wrapper over Platform.DbTool: creates the local roles + database and stores the connection strings
           in the API's user-secrets. Needs only dotnet; the admin password comes from PG_ADMIN_PASSWORD or pgpass.
.EXAMPLE   pwsh scripts/db-setup.ps1            # setup
           pwsh scripts/db-setup.ps1 -Command info
#>
[CmdletBinding()]
param(
  [ValidateSet('setup', 'info')][string]$Command = 'setup',
  [string]$Database = 'dsr_dev'
)
$ErrorActionPreference = 'Stop'
$tool = Join-Path (Split-Path -Parent $PSScriptRoot) 'src/api/tools/Platform.DbTool'
dotnet run --project $tool -- $Command $Database
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
