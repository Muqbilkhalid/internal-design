#!/usr/bin/env pwsh
<#
.SYNOPSIS  Pre-merge check (replaces CI until go-live): repo hygiene + build + tests + dependency audit.
           Paste the summary in the PR (git.md §4). Owner: Tech Lead.
.EXAMPLE   pwsh scripts/check.ps1
.EXAMPLE   pwsh scripts/check.ps1 -App api -Integration
#>
param(
  [ValidateSet('all', 'api', 'web', 'mobile')] [string]$App = 'all',
  [switch]$Integration
)
. (Join-Path $PSScriptRoot '_common.ps1')

# 1. Repo hygiene: no tracked file may match the ignore rules; no obvious secrets in tracked files.
if (Get-Command git -ErrorAction SilentlyContinue) {
  Push-Location $RepoRoot
  try {
    $ignoredTracked = @(git ls-files -ci --exclude-standard)
    if ($ignoredTracked.Count -gt 0) { Add-Result 'repo' 'ignored files' 'FAIL' ("tracked but ignored: " + ($ignoredTracked -join ', ')) }
    else { Add-Result 'repo' 'ignored files' 'PASS' }

    $patterns = @('-----BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY-----', 'AKIA[0-9A-Z]{16}', 'AIza[0-9A-Za-z_\-]{35}',
                  '(?i)(password|secret|apikey|api_key|connectionstring)\s*[:=]\s*"[^"$\{<][^"]{5,}"')
    $hits = @(git grep -nIE ($patterns -join '|') -- . ':!docs/**' ':!**/*.example*' ':!scripts/check.ps1' 2>$null)
    if ($hits.Count -gt 0) { Add-Result 'repo' 'secret scan' 'FAIL' ("possible secrets: " + (($hits | Select-Object -First 5) -join ' | ')) }
    else { Add-Result 'repo' 'secret scan' 'PASS' 'basic patterns; gitleaks with CI later' }
  } finally { Pop-Location }
} else { Add-Result 'repo' 'hygiene' 'SKIP' 'git not on PATH' }

# 2. Build and tests (results are collected in the same summary).
. (Join-Path $PSScriptRoot 'build.ps1') -App $App -NoSummaryExit
. (Join-Path $PSScriptRoot 'test.ps1')  -App $App -Integration:$Integration -NoSummaryExit

# 3. Dependency audit (known vulnerabilities, high and above).
foreach ($name in (Resolve-Apps $App)) {
  $dir = $Apps[$name].Path
  if (-not (Get-ChildItem -Path $dir -Filter $Apps[$name].Marker -File -ErrorAction SilentlyContinue)) { continue }
  switch ($name) {
    'api' {
      Push-Location $dir
      try {
        $out = (dotnet list package --vulnerable --include-transitive 2>&1) -join "`n"
        if ($out -match '(?m)\b(High|Critical)\b') { Add-Result $name 'vuln audit' 'FAIL' 'High/Critical NuGet vulnerabilities' }
        else { Add-Result $name 'vuln audit' 'PASS' }
      } finally { Pop-Location }
    }
    'web'    { Invoke-Step $name 'vuln audit' $dir 'npm' @('audit', '--audit-level=high', '--omit=dev') }
    'mobile' { Invoke-Step $name 'outdated'   $dir 'flutter' @('pub', 'outdated', '--no-dev-dependencies') }
  }
}

# 4. Migration apply test: runs inside the API integration tests (Testcontainers) when -Integration is set.
if (-not $Integration -and $App -in 'all', 'api') {
  Add-Result 'api' 'migration test' 'SKIP' 'run with -Integration before merging migrations (git.md §4)'
}

Complete-Run 'Check'
