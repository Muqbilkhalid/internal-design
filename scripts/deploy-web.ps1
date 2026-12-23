<#
.SYNOPSIS  Manual deploy of the web app to a local environment (today: staging on this server, no Docker).
           Builds with `npm run build` (tsc + vite build), copies dist to <root>\web (previous kept for rollback) and
           serves it with scripts/static-host.mjs (Node built-ins) on its port; /api, /hubs, /health are proxied to the environment's API (same origin, no CORS).
           Owner: Tech Lead.
.EXAMPLE   pwsh scripts/deploy-web.ps1 -Environment staging
           pwsh scripts/deploy-web.ps1 -Environment staging -Rollback
           pwsh scripts/deploy-web.ps1 -Environment staging -Stop
.NOTES     static-host.mjs is a local static host only. In the cloud the same dist is served by nginx (infra/cloud).
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)][ValidateSet('staging')][string]$Environment,
  [switch]$Rollback, [switch]$Stop, [switch]$StartOnly, [switch]$CleanInstall
)
. (Join-Path $PSScriptRoot '_env.ps1')
$e = Get-DsrEnvironment $Environment
$current = Join-Path $e.Root 'web'
$previous = Join-Path $e.Root 'web-prev'

Stop-DsrProcess $e 'web'
if ($Stop) { exit 0 }

if ($Rollback) {
  if (-not (Test-Path $previous)) { Write-Host 'no previous build to roll back to' -ForegroundColor Red; exit 1 }
  if (Test-Path $current) { Remove-Item $current -Recurse -Force }
  Move-Item $previous $current
} elseif (-not $StartOnly) {
  Write-Step "[$Environment] npm run build"
  Push-Location $WebDir
  try {
    # npm ci only when asked or on a fresh checkout: it fails while a dev server holds node_modules files open.
    if ($CleanInstall -or -not (Test-Path 'node_modules')) { & npm ci --no-audit --no-fund | Out-Host; if ($LASTEXITCODE -ne 0) { exit 1 } }
    # Same-origin build: the API base is the page origin (VITE_API_BASE_URL unset), /api goes through the host.
    $env:VITE_API_BASE_URL = ''
    & npm run build | Out-Host; if ($LASTEXITCODE -ne 0) { Write-Host 'build failed; the running build was not changed' -ForegroundColor Red; exit 1 }
  } finally { Pop-Location }
  if (Test-Path $previous) { Remove-Item $previous -Recurse -Force }
  if (Test-Path $current) { Move-Item $current $previous }
  Copy-Item (Join-Path $WebDir 'dist') $current -Recurse
}

Write-Step "[$Environment] serve web on http://localhost:$($e.WebPort) (/api -> :$($e.ApiPort))"
if (-not (Test-PortFree $e.WebPort)) { Write-Host "port $($e.WebPort) is in use" -ForegroundColor Red; exit 1 }
# scripts/static-host.mjs uses Node built-ins only: it never locks src/web/node_modules (npm ci keeps working).
$hostScript = Join-Path $PSScriptRoot 'static-host.mjs'
$web = Start-DsrProcess 'node' @("`"$hostScript`"", '--dir', "`"$current`"", '--port', "$($e.WebPort)", '--api', "http://localhost:$($e.ApiPort)") `
  $e.Root @{} (Join-Path $e.Root 'logs/web')
Save-Pid $e 'web' $web.Id
if (-not (Wait-Http "http://localhost:$($e.WebPort)/" 60)) { Write-Host "web not reachable; logs: $($e.Root)\logs\web.*.log" -ForegroundColor Red; exit 1 }
Write-Host "[$Environment] web deployed: http://localhost:$($e.WebPort)/ (pid $($web.Id))" -ForegroundColor Green
