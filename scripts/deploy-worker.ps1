<#
.SYNOPSIS  Manual deploy of the background Worker (retention purge, outbox, digests) to staging on this server (no Docker).
           Publishes Release, swaps the folder (previous kept for rollback), starts it with the environment's secrets
           as environment variables and confirms from its log that the host started. Owner: Tech Lead / DevOps.
.EXAMPLE   pwsh scripts/deploy-worker.ps1 -Environment staging
           pwsh scripts/deploy-worker.ps1 -Environment staging -Rollback
           pwsh scripts/deploy-worker.ps1 -Environment staging -Stop
.NOTES     Needs user-secrets ConnectionStrings:Default and ConnectionStrings:Retention (the retention login purges data).
           The Worker has no port; "started" is checked in <root>\logs\worker.out.log. Run migrate.ps1 first.
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)][ValidateSet('staging')][string]$Environment,
  [switch]$Rollback, [switch]$Stop, [switch]$StartOnly
)
. (Join-Path $PSScriptRoot '_env.ps1')
$e = Get-DsrEnvironment $Environment
$workerProject = Join-Path $RepoRoot 'src/api/src/Platform.Worker/Platform.Worker.csproj'
$current = Join-Path $e.Root 'worker'
$previous = Join-Path $e.Root 'worker-prev'

Stop-DsrProcess $e 'worker'
if ($Stop) { exit 0 }

if ($Rollback) {
  if (-not (Test-Path $previous)) { Write-Host 'no previous build to roll back to' -ForegroundColor Red; exit 1 }
  Write-Step "[$Environment] rollback: worker-prev -> worker"
  $failed = Join-Path $e.Root 'worker-failed'
  if (Test-Path $failed) { Remove-Item $failed -Recurse -Force }
  if (Test-Path $current) { Move-Item $current $failed }
  Move-Item $previous $current
} elseif (-not $StartOnly) {
  Write-Step "[$Environment] dotnet publish Worker (Release)"
  $next = Join-Path $e.Root 'worker-next'
  if (Test-Path $next) { Remove-Item $next -Recurse -Force }
  & dotnet publish $workerProject -c Release -o $next --nologo | Out-Host
  if ($LASTEXITCODE -ne 0) { Write-Host 'publish failed; the running build was not changed' -ForegroundColor Red; exit 1 }
  if (Test-Path $previous) { Remove-Item $previous -Recurse -Force }
  if (Test-Path $current) { Move-Item $current $previous }
  Move-Item $next $current
  Set-Content (Join-Path $current 'DEPLOYED.txt') ("{0:u} commit {1}" -f (Get-Date), (& git -C $RepoRoot rev-parse --short HEAD 2>$null))
}

Write-Step "[$Environment] start Worker"
$s = Get-DsrSecrets $e
foreach ($k in 'ConnectionStrings:Default', 'ConnectionStrings:Retention') {
  if (-not $s.ContainsKey($k)) { Write-Host "$k missing in user-secrets '$($e.SecretsId)'. The Worker needs the retention login to purge." -ForegroundColor Red; exit 1 }
}
$runEnv = @{
  DOTNET_ENVIRONMENT            = $e.AspNetEnv
  ASPNETCORE_ENVIRONMENT        = $e.AspNetEnv
  ConnectionStrings__Default    = $s['ConnectionStrings:Default']
  ConnectionStrings__Retention  = $s['ConnectionStrings:Retention']
}
$logBase = Join-Path $e.Root 'logs/worker'
$w = Start-DsrProcess 'dotnet' @('Platform.Worker.dll') $current $runEnv $logBase
Save-Pid $e 'worker' $w.Id

# The Worker has no HTTP endpoint: wait for the host's "Application started" line, and fail if the process exits.
$deadline = (Get-Date).AddSeconds(60)
$started = $false
while ((Get-Date) -lt $deadline) {
  Start-Sleep -Seconds 2
  $out = Join-Path $e.Root 'logs/worker.out.log'
  if ((Test-Path $out) -and (Select-String -Path $out -Pattern 'Application started' -Quiet)) { $started = $true; break }
  if (-not (Get-Process -Id $w.Id -ErrorAction SilentlyContinue)) { break }
}
if (-not $started) {
  Write-Host "Worker did not start; logs: $($e.Root)\logs\worker.*.log. Roll back: pwsh scripts/deploy-worker.ps1 -Environment $Environment -Rollback" -ForegroundColor Red
  exit 1
}
Write-Host "[$Environment] Worker started (pid $($w.Id)); log: $($e.Root)\logs\worker.out.log" -ForegroundColor Green
