# Shared helpers for the environment scripts (dev.ps1, migrate.ps1, deploy-*.ps1, backup-db.ps1, restore-db.ps1).
# Owner: Tech Lead. PowerShell 7.4+. Local environments only (no Docker); see docs/operations/environments.md.
# Secrets never live in the repo: dev uses the API project's user-secrets (id dsr-platform-api), staging its own
# user-secrets store (id dsr-platform-api-staging). Values are read at run time and passed as environment variables.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:RepoRoot = Split-Path -Parent $PSScriptRoot
$script:ApiProject = Join-Path $RepoRoot 'src/api/src/Platform.Api/Platform.Api.csproj'
$script:DbToolProject = Join-Path $RepoRoot 'src/api/tools/Platform.DbTool/Platform.DbTool.csproj'
$script:WebDir = Join-Path $RepoRoot 'src/web'

function Get-DsrEnvironment([ValidateSet('dev', 'staging')][string]$Name) {
  $base = if ($env:DSR_DEPLOY_ROOT) { $env:DSR_DEPLOY_ROOT } else { Join-Path $env:LOCALAPPDATA 'dsr' }
  switch ($Name) {
    'dev' {
      [pscustomobject]@{ Name = 'dev'; Database = 'dsr_dev'; SecretsId = $null; AspNetEnv = 'Development'
        # 5180, not Vite's default 5173 (already used on this server by another app).
        ApiPort = 5189; WebPort = 5180; Root = Join-Path $base 'dev' }
    }
    'staging' {
      [pscustomobject]@{ Name = 'staging'; Database = 'dsr_staging'; SecretsId = 'dsr-platform-api-staging'; AspNetEnv = 'Staging'
        ApiPort = 5300; WebPort = 5301; Root = Join-Path $base 'staging'
        # p8 M6 (client, 2026-12-24): the API also listens on this server's Tailscale address so the client's Mac
        # (iOS simulator test build) can reach it. Staging only; never production. localhost stays.
        ApiExtraHosts = @('100.123.153.8') }
    }
  }
}

function Write-Step([string]$Text) { Write-Host "`n>> $Text" -ForegroundColor Cyan }

# Runs Platform.DbTool against the environment's database (DSR_SECRETS_ID selects the secrets store).
function Invoke-DbTool($Env, [string[]]$Arguments, [hashtable]$ExtraEnv = @{}) {
  $saved = @{}
  $vars = @{ DSR_SECRETS_ID = $Env.SecretsId } + $ExtraEnv
  foreach ($k in $vars.Keys) { $saved[$k] = [Environment]::GetEnvironmentVariable($k); [Environment]::SetEnvironmentVariable($k, $vars[$k]) }
  try {
    & dotnet run --project $DbToolProject -- @Arguments | Out-Host
    return [int]$LASTEXITCODE
  } finally {
    foreach ($k in $saved.Keys) { [Environment]::SetEnvironmentVariable($k, $saved[$k]) }
  }
}

# Reads the environment's user-secrets into a hashtable (values stay in memory only).
function Get-DsrSecrets($Env) {
  $target = if ($Env.SecretsId) { @('--id', $Env.SecretsId) } else { @('--project', $ApiProject) }
  $map = @{}
  foreach ($line in (& dotnet user-secrets list @target 2>$null)) {
    $i = $line.IndexOf(' = ')
    if ($i -gt 0) { $map[$line.Substring(0, $i)] = $line.Substring($i + 3) }
  }
  return $map
}

# PostgreSQL client tools: PATH first, then $env:PG_BIN, then the local install (D:\PostgreSQL\17\bin).
function Get-PgTool([string]$Name) {
  $cmd = Get-Command $Name -ErrorAction SilentlyContinue
  if ($cmd) { return $cmd.Source }
  foreach ($dir in @($env:PG_BIN, 'D:\PostgreSQL\17\bin', 'C:\Program Files\PostgreSQL\17\bin')) {
    if ($dir -and (Test-Path (Join-Path $dir "$Name.exe"))) { return (Join-Path $dir "$Name.exe") }
  }
  throw "$Name not found (add the PostgreSQL 17 bin folder to PATH or set PG_BIN)."
}

function Wait-Http([string]$Url, [int]$TimeoutSec = 90) {
  $deadline = (Get-Date).AddSeconds($TimeoutSec)
  while ((Get-Date) -lt $deadline) {
    try {
      $r = Invoke-WebRequest -Uri $Url -TimeoutSec 5 -SkipHttpErrorCheck
      if ($r.StatusCode -eq 200) { return $true }
    } catch { }
    Start-Sleep -Seconds 2
  }
  return $false
}

function Test-PortFree([int]$Port) {
  -not (Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)
}

# Starts a hidden background process with its own environment variables; returns the process.
function Start-DsrProcess([string]$File, [string[]]$Arguments, [string]$WorkDir, [hashtable]$Environment, [string]$LogBase) {
  New-Item -ItemType Directory -Force -Path (Split-Path $LogBase) | Out-Null
  # Start-Process -Redirect* creates the child with inherited handles, so it keeps the caller's stdout pipe open and a
  # chained command (`a; b`, `| tee`, a run harness) waits until the API exits. ShellExecute (UseShellExecute=true)
  # inherits no handles: cmd.exe does the redirection to the log files. Variables are set in this process around
  # the start (ShellExecute cannot take an Environment table) and restored.
  $saved = @{}
  foreach ($k in $Environment.Keys) { $saved[$k] = [Environment]::GetEnvironmentVariable($k); [Environment]::SetEnvironmentVariable($k, [string]$Environment[$k]) }
  try {
    $line = (@($File) + $Arguments | ForEach-Object { if ($_ -match '\s' -and $_ -notmatch '^".*"$') { '"' + $_ + '"' } else { $_ } }) -join ' '  # callers may pass pre-quoted args
    $psi = [System.Diagnostics.ProcessStartInfo]::new('cmd.exe')
    $psi.Arguments = "/d /s /c `"$line > `"$LogBase.out.log`" 2> `"$LogBase.err.log`"`""
    $psi.WorkingDirectory = $WorkDir
    $psi.UseShellExecute = $true
    $psi.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden
    [System.Diagnostics.Process]::Start($psi)
  } finally { foreach ($k in $saved.Keys) { [Environment]::SetEnvironmentVariable($k, $saved[$k]) } }
}

# Process ids are kept in <root>\run\<name>.pid; Stop kills the whole tree (dotnet run / node children too).
function Save-Pid($Env, [string]$Name, [int]$ProcessId) {
  $dir = Join-Path $Env.Root 'run'; New-Item -ItemType Directory -Force -Path $dir | Out-Null
  Set-Content -Path (Join-Path $dir "$Name.pid") -Value $ProcessId
}

function Stop-DsrProcess($Env, [string]$Name) {
  $file = Join-Path $Env.Root "run/$Name.pid"
  if (-not (Test-Path $file)) { return }
  $processId = [int](Get-Content $file -Raw)
  if (Get-Process -Id $processId -ErrorAction SilentlyContinue) {
    & taskkill.exe /PID $processId /T /F | Out-Null
    Write-Host "stopped $Name (pid $processId)"
  }
  Remove-Item $file -Force
}
