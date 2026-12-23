# Shared helpers for build.ps1 / test.ps1 / check.ps1. Owner: Tech Lead. PowerShell 7+.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:RepoRoot = Split-Path -Parent $PSScriptRoot
$script:Apps = [ordered]@{
  api    = @{ Path = Join-Path $RepoRoot 'src/api';    Marker = '*.sln*';       Tool = 'dotnet'  }
  web    = @{ Path = Join-Path $RepoRoot 'src/web';    Marker = 'package.json';  Tool = 'npm'     }
  mobile = @{ Path = Join-Path $RepoRoot 'src/mobile'; Marker = 'pubspec.yaml';  Tool = 'flutter' }
}
# Keep results when build.ps1 / test.ps1 are dot-sourced by check.ps1 (one shared summary).
if (-not (Get-Variable -Name Results -Scope Script -ErrorAction SilentlyContinue)) {
  $script:Results = [System.Collections.Generic.List[object]]::new()
}

function Resolve-Apps([string]$App) {
  if ($App -eq 'all') { return @($Apps.Keys) }
  if (-not $Apps.Contains($App)) { throw "Unknown app '$App'. Use api, web, mobile or all." }
  return @($App)
}

# Returns $true when the app is scaffolded and its tool is installed; otherwise records SKIP.
function Test-AppReady([string]$Name) {
  $a = $Apps[$Name]
  if (-not (Get-ChildItem -Path $a.Path -Filter $a.Marker -File -ErrorAction SilentlyContinue | Select-Object -First 1)) {
    Add-Result $Name 'scaffold' 'SKIP' "no $($a.Marker) in $($a.Path) (not scaffolded yet)"; return $false
  }
  if (-not (Get-Command $a.Tool -ErrorAction SilentlyContinue)) {
    Add-Result $Name 'tooling' 'FAIL' "'$($a.Tool)' is not on PATH (see scripts/README.md prerequisites)"; return $false
  }
  return $true
}

function Add-Result([string]$App, [string]$Step, [string]$Status, [string]$Detail = '') {
  $Results.Add([pscustomobject]@{ App = $App; Step = $Step; Status = $Status; Detail = $Detail })
  $color = @{ PASS = 'Green'; FAIL = 'Red'; SKIP = 'Yellow' }[$Status]
  Write-Host ("[{0}] {1,-7} {2,-14} {3}" -f $Status, $App, $Step, $Detail) -ForegroundColor $color
}

# Runs a native command in a folder; records PASS/FAIL by exit code.
function Invoke-Step([string]$App, [string]$Step, [string]$WorkDir, [string]$Exe, [string[]]$Arguments) {
  Write-Host "`n>> [$App] $Step : $Exe $($Arguments -join ' ')" -ForegroundColor Cyan
  Push-Location $WorkDir
  try {
    & $Exe @Arguments
    if ($LASTEXITCODE -eq 0) { Add-Result $App $Step 'PASS' } else { Add-Result $App $Step 'FAIL' "exit code $LASTEXITCODE" }
  } catch {
    Add-Result $App $Step 'FAIL' $_.Exception.Message
  } finally { Pop-Location }
}

function Test-NpmScript([string]$WorkDir, [string]$Name) {
  $pkg = Get-Content (Join-Path $WorkDir 'package.json') -Raw | ConvertFrom-Json
  return ($null -ne $pkg.scripts) -and ($pkg.scripts.PSObject.Properties.Name -contains $Name)
}

# Prints the summary table and exits 1 when any step failed.
function Complete-Run([string]$Title) {
  Write-Host "`n==== $Title summary ====" -ForegroundColor Cyan
  $Results | Format-Table -AutoSize | Out-String | Write-Host
  $failed = @($Results | Where-Object Status -eq 'FAIL').Count
  if ($failed -gt 0) { Write-Host "$failed step(s) FAILED" -ForegroundColor Red; exit 1 }
  Write-Host 'All steps passed or were skipped.' -ForegroundColor Green; exit 0
}
