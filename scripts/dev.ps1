<#
.SYNOPSIS  Starts the local dev environment with one command: checks the prerequisites, prepares dsr_dev
           (setup + migrate + JWT key when needed), then runs the API (dotnet run) and the web dev server (Vite,
           /api proxied to the API). No Docker. Owner: Tech Lead.
.EXAMPLE   pwsh scripts/dev.ps1              # API in the background, Vite in the foreground; Ctrl+C stops both
           pwsh scripts/dev.ps1 -Detach      # both in the background (logs in %LOCALAPPDATA%\dsr\dev\logs)
           pwsh scripts/dev.ps1 -Stop        # stops what -Detach started
           pwsh scripts/dev.ps1 -SkipDb      # skip the database step
#>
[CmdletBinding()]
param([switch]$Detach, [switch]$Stop, [switch]$SkipDb, [switch]$ApiOnly)
. (Join-Path $PSScriptRoot '_env.ps1')
$e = Get-DsrEnvironment dev

if ($Stop) { Stop-DsrProcess $e 'web'; Stop-DsrProcess $e 'api'; exit 0 }

Write-Step 'Prerequisites'
$problems = @()
if ($PSVersionTable.PSVersion -lt [version]'7.4') { $problems += "PowerShell 7.4+ needed (found $($PSVersionTable.PSVersion))" }
foreach ($tool in 'dotnet', 'node') { if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { $problems += "'$tool' is not on PATH" } }
if (-not (Get-NetTCPConnection -LocalPort 5432 -State Listen -ErrorAction SilentlyContinue)) {
  $problems += 'PostgreSQL is not listening on localhost:5432 (Windows service postgresql-17)'
}
foreach ($p in @($e.ApiPort) + $(if ($ApiOnly) { @() } else { @($e.WebPort) })) { if (-not (Test-PortFree $p)) { $problems += "port $p is already in use (dev.ps1 -Stop?)" } }
if ($problems) { $problems | ForEach-Object { Write-Host "  FAIL $_" -ForegroundColor Red }; exit 1 }
Write-Host "  dotnet $(dotnet --version), node $(node --version), PostgreSQL on 5432: OK" -ForegroundColor Green

if (-not $SkipDb) {
  Write-Step 'Database dsr_dev'
  $secrets = Get-DsrSecrets $e
  if (-not $secrets.ContainsKey('ConnectionStrings:Migrator')) {
    if ((Invoke-DbTool $e @('setup', $e.Database)) -ne 0) { exit 1 }
  }
  if ((Invoke-DbTool $e @('migrate')) -ne 0) { exit 1 }
  if ((Invoke-DbTool $e @('gen-jwt-key')) -ne 0) { exit 1 }
}

if (-not $ApiOnly -and -not (Test-Path (Join-Path $WebDir 'node_modules'))) {
  Write-Step 'npm ci (first run)'
  Push-Location $WebDir; try { & npm ci; if ($LASTEXITCODE -ne 0) { exit 1 } } finally { Pop-Location }
}

Write-Step "API on http://localhost:$($e.ApiPort)"
$logs = Join-Path $e.Root 'logs'
$api = Start-DsrProcess 'dotnet' @('run', '--project', "`"$ApiProject`"", '--no-launch-profile', '--urls', "http://localhost:$($e.ApiPort)") `
  $RepoRoot @{ ASPNETCORE_ENVIRONMENT = 'Development' } (Join-Path $logs 'api')
Save-Pid $e 'api' $api.Id
if (-not (Wait-Http "http://localhost:$($e.ApiPort)/health/ready" 180)) {
  Write-Host "API did not become ready; see $logs\api.*.log" -ForegroundColor Red; Stop-DsrProcess $e 'api'; exit 1
}
Write-Host "  /health/ready 200" -ForegroundColor Green
if ($ApiOnly) { Write-Host "API running (pid $($api.Id)); stop with: pwsh scripts/dev.ps1 -Stop"; exit 0 }

$vite = Join-Path $WebDir 'node_modules/vite/bin/vite.js'
$viteArgs = @("`"$vite`"", '--port', "$($e.WebPort)", '--strictPort')
$webEnv = @{ API_PROXY_TARGET = "http://localhost:$($e.ApiPort)" }
if ($Detach) {
  Write-Step "Web on http://localhost:$($e.WebPort) (background)"
  $web = Start-DsrProcess 'node' $viteArgs $WebDir $webEnv (Join-Path $logs 'web')
  Save-Pid $e 'web' $web.Id
  if (-not (Wait-Http "http://localhost:$($e.WebPort)/" 60)) { Write-Host "web did not start; see $logs\web.*.log" -ForegroundColor Red; exit 1 }
  Write-Host "Dev is up: web http://localhost:$($e.WebPort)  api http://localhost:$($e.ApiPort). Stop: pwsh scripts/dev.ps1 -Stop" -ForegroundColor Green
  exit 0
}

Write-Step "Web on http://localhost:$($e.WebPort) (Ctrl+C stops web and API)"
$env:API_PROXY_TARGET = $webEnv.API_PROXY_TARGET
Push-Location $WebDir
try { & node $vite --port $e.WebPort --strictPort } finally { Pop-Location; Stop-DsrProcess $e 'api' }
