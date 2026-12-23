#!/usr/bin/env pwsh
<#
.SYNOPSIS  Run unit (and optionally integration) tests for the apps. Owner: Tech Lead.
.EXAMPLE   pwsh scripts/test.ps1                      # unit tests, all apps
.EXAMPLE   pwsh scripts/test.ps1 -App api -Integration # also integration tests (native PostgreSQL 17, no Docker)
#>
param(
  [ValidateSet('all', 'api', 'web', 'mobile')] [string]$App = 'all',
  [switch]$Integration,
  [switch]$NoSummaryExit
)
. (Join-Path $PSScriptRoot '_common.ps1')

foreach ($name in (Resolve-Apps $App)) {
  if (-not (Test-AppReady $name)) { continue }
  $dir = $Apps[$name].Path
  switch ($name) {
    'api' {
      # Integration tests are tagged [Trait("Category","Integration")] (coding-standards.md).
      $filter = if ($Integration) { '' } else { 'Category!=Integration' }
      $testArgs = @('test', '-c', 'Release', '--logger', 'trx', '--collect:XPlat Code Coverage',
                    '--results-directory', (Join-Path $RepoRoot 'TestResults/api'))
      if ($filter) { $testArgs += @('--filter', $filter) }
      Invoke-Step $name ($(if ($Integration) { 'test+integr' } else { 'unit tests' })) $dir 'dotnet' $testArgs
      # No Docker check (M5): the integration tests use the native PostgreSQL 17 on localhost:5432
      # (dsr_dev secrets); they fail on their own when it is unreachable.
    }
    'web' {
      if (-not (Test-Path (Join-Path $dir 'node_modules'))) { Invoke-Step $name 'install' $dir 'npm' @('ci', '--no-audit', '--no-fund') }
      Invoke-Step $name 'unit tests' $dir 'npm' @('run', 'test')   # package.json test = vitest --run; add --coverage once @vitest/coverage-v8 is a devDependency (M5 open point)
    }
    'mobile' {
      Invoke-Step $name 'unit tests' $dir 'flutter' @('test', '--coverage')
    }
  }
}
if (-not $NoSummaryExit) { Complete-Run 'Test' }
