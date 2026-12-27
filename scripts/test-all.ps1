#!/usr/bin/env pwsh
<#
.SYNOPSIS  One local command that runs every automated suite in order and writes a run report.
           Owner: QA / Tech Lead. Local use only (not CI/CD). PowerShell 7.4+.
.DESCRIPTION
  Suites, in order (names for -Only / -Skip):
    api-unit, api-arch, api-integration   dotnet test per project in src/api/tests (trx parsed)
    web-typecheck, web-lint, web-vitest   src/web
    smoke                                 scripts/smoke.ps1 -Environment staging
    browser                               Playwright B1-B4 (src/web/e2e/*.spec.ts, AR + EN, Chromium headless), staging
    uat                                   Playwright UAT suites src/web/e2e/uat (probe/survey/cleanup specs excluded), staging
    k6                                    only with -K6; staging URLs only (anything else is refused)
    mobile                                scripts/mobile-e2e.ps1 on the Mac (skip with -SkipMobile)
  Continues after a failure. A suite whose prerequisite is missing (staging down, key file missing) is SKIP with the reason.
  Provider-dependent checks (Firebase push, Apple/Google sign-in, Msegat SMS, real email) are always listed as SKIP.
  Secrets: the test-support key is read from env DSR_TEST_SUPPORT_KEY or %LOCALAPPDATA%\dsr\secrets\test-support-key.txt, handed to
  child processes through the environment only, and removed from every log excerpt. The UAT admin password is read by
  src/web/scripts/uat-run.mjs from %LOCALAPPDATA%\dsr\uat\uat-accounts.md. Nothing secret is printed or written to the report.
  Raw logs go to %TEMP%\dsr-test-all\<stamp>\ (outside the repo). Every process it starts is stopped before it exits.
  Report: docs/testing/runs/<yyyy-MM-dd-HHmm>.md. Exit code 1 if any suite FAILs.
.EXAMPLE   pwsh scripts/test-all.ps1 -SkipMobile
.EXAMPLE   pwsh scripts/test-all.ps1 -Only api-unit,web-vitest
.EXAMPLE   pwsh scripts/test-all.ps1 -K6 -K6Profile smoke
#>
[CmdletBinding()]
param(
  [string[]]$Only,
  [string[]]$Skip,
  [switch]$K6,
  [ValidateSet('smoke', 'load', 'spike')][string]$K6Profile = 'load',
  [string]$K6Api = 'http://localhost:5300',   # staging only: http://localhost:5300 or :5310 (temporary API on the staging DB)
  [switch]$SkipMobile,
  [string]$StagingApi = 'http://localhost:5300',
  [string]$StagingWeb = 'http://localhost:5301'
)
$ErrorActionPreference = 'Continue'
$repo = Split-Path -Parent $PSScriptRoot
$web = Join-Path $repo 'src\web'
$stamp = Get-Date -Format 'yyyy-MM-dd-HHmm'
$logDir = Join-Path $env:TEMP "dsr-test-all\$stamp"
New-Item -ItemType Directory -Force $logDir | Out-Null
$runsDir = Join-Path $repo 'docs\testing\runs'
New-Item -ItemType Directory -Force $runsDir | Out-Null
$reportPath = Join-Path $runsDir "$stamp.md"
$all = 'api-unit', 'api-arch', 'api-integration', 'web-typecheck', 'web-lint', 'web-vitest', 'smoke', 'browser', 'uat', 'k6', 'mobile'

# --- k6 guard first: refuse non-staging before anything runs ---
if ($K6 -and ($K6Api.TrimEnd('/') -notin @('http://localhost:5300', 'http://localhost:5310'))) {
  Write-Error "Refused: -K6Api '$K6Api' is not a staging URL (allowed: http://localhost:5300, http://localhost:5310). Nothing was run."
  exit 2
}

# --- secrets (never printed) ---
$secrets = [System.Collections.Generic.List[string]]::new()
$tsKey = $env:DSR_TEST_SUPPORT_KEY
if (-not $tsKey) {
  $kf = Join-Path $env:LOCALAPPDATA 'dsr\secrets\test-support-key.txt'
  if (Test-Path $kf) { $tsKey = (Get-Content $kf -Raw).Trim() }
}
if ($tsKey) { $env:DSR_TEST_SUPPORT_KEY = $tsKey; $secrets.Add($tsKey) }
function Hide-Secrets([string]$Text) { foreach ($s in $secrets) { if ($s) { $Text = $Text.Replace($s, '***') } }; $Text -replace '\x1b\[[0-9;]*m', '' }

# children: no lingering build servers / node reuse
$env:MSBUILDDISABLENODEREUSE = '1'
$env:UseSharedCompilation = 'false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:CI = ''

$procs = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
$results = [System.Collections.Generic.List[object]]::new()
$tmpFiles = [System.Collections.Generic.List[string]]::new()

function Q([string]$s) { if ($s -match '\s') { '"' + $s + '"' } else { $s } }

function Invoke-Proc([string]$File, [string[]]$ArgList, [string]$Cwd, [string]$Log, [int]$TimeoutSec) {
  $exe = (Get-Command $File -ErrorAction Stop | Select-Object -First 1).Source
  $p = Start-Process -FilePath $exe -ArgumentList ($ArgList | ForEach-Object { Q $_ }) -WorkingDirectory $Cwd `
    -RedirectStandardOutput $Log -RedirectStandardError "$Log.err" -PassThru -NoNewWindow
  $null = $p.Handle
  $procs.Add($p)
  if (-not $p.WaitForExit($TimeoutSec * 1000)) {
    & taskkill /PID $p.Id /T /F 2>&1 | Out-Null
    return [pscustomobject]@{ Exit = -1; TimedOut = $true }
  }
  $p.WaitForExit()
  [pscustomobject]@{ Exit = $p.ExitCode; TimedOut = $false }
}

function Get-Tail([string]$Log, [int]$Lines = 6) {
  $t = ''
  foreach ($f in @("$Log.err", $Log)) {
    if (Test-Path $f) { $t += (Get-Content $f -Tail 40 -ErrorAction SilentlyContinue | Where-Object { $_.Trim() } | Select-Object -Last $Lines) -join "`n"; $t += "`n" }
  }
  $lines = (Hide-Secrets $t) -split "`n" | Where-Object { $_.Trim() } | Select-Object -Last $Lines
  ($lines -join ' | ').Trim()
}

function Add-Result([string]$Name, [string]$Status, [int]$Passed = 0, [int]$Failed = 0, [int]$Skipped = 0, [double]$Secs = 0, [string]$Note = '', [string[]]$Fails = @()) {
  $results.Add([pscustomobject]@{ Name = $Name; Status = $Status; Passed = $Passed; Failed = $Failed; Skipped = $Skipped; Secs = $Secs; Note = $Note; Fails = $Fails })
  $color = @{ PASS = 'Green'; FAIL = 'Red'; SKIP = 'Yellow' }[$Status]
  Write-Host ("[{0}] {1,-16} pass {2} fail {3} skip {4}  {5:N0}s  {6}" -f $Status, $Name, $Passed, $Failed, $Skipped, $Secs, $Note) -ForegroundColor $color
}

function Test-Wanted([string]$Name) {
  if ($Only -and ($Name -notin $Only)) { return 'not in -Only' }
  if ($Skip -and ($Name -in $Skip)) { return 'excluded by -Skip' }
  return $null
}

$stagingUp = $null
function Test-Staging {
  if ($null -ne $script:stagingUp) { return $script:stagingUp }
  $script:stagingUp = ''
  try {
    $h = Invoke-WebRequest "$StagingApi/health/ready" -UseBasicParsing -TimeoutSec 10
    if ($h.Content -notmatch 'Healthy') { $script:stagingUp = "staging API not Healthy ($StagingApi/health/ready)" }
    $w = Invoke-WebRequest $StagingWeb -UseBasicParsing -TimeoutSec 10
    if ($w.StatusCode -ne 200 -and -not $script:stagingUp) { $script:stagingUp = "staging web not answering ($StagingWeb)" }
  } catch { $script:stagingUp = "staging not reachable ($($_.Exception.Message.Split("`n")[0]))" }
  return $script:stagingUp
}

function Read-Trx([string]$Dir) {
  $p = 0; $f = 0; $s = 0; $names = @()
  foreach ($trx in Get-ChildItem $Dir -Filter *.trx -ErrorAction SilentlyContinue) {
    [xml]$x = Get-Content $trx.FullName -Raw
    $c = $x.TestRun.ResultSummary.Counters
    if ($c) { $p += [int]$c.passed; $f += [int]$c.failed; $s += ([int]$c.total - [int]$c.executed) + [int]$c.notExecuted }
    foreach ($r in $x.TestRun.Results.UnitTestResult) { if ($r.outcome -eq 'Failed') { $names += $r.testName } }
  }
  [pscustomobject]@{ Passed = $p; Failed = $f; Skipped = $s; Names = $names }
}

function Read-Playwright([string]$Json) {
  $j = Get-Content $Json -Raw | ConvertFrom-Json -Depth 100
  $fails = [System.Collections.Generic.List[string]]::new()
  $walk = $null
  $walk = {
    param($s)
    foreach ($sp in $s.specs) {
      foreach ($t in $sp.tests) {
        if ($t.status -eq 'unexpected') {
          $err = ($t.results | Select-Object -Last 1).error.message
          $first = if ($err) { (Hide-Secrets $err) -split "`n" | Where-Object { $_.Trim() } | Select-Object -First 1 } else { '' }
          if ($first.Length -gt 140) { $first = $first.Substring(0, 140) }
          $fails.Add("$($sp.file) [$($t.projectName)] $($sp.title): $first")
        }
      }
    }
    foreach ($c in $s.suites) { & $walk $c }
  }
  foreach ($s in $j.suites) { & $walk $s }
  [pscustomobject]@{ Passed = [int]$j.stats.expected + [int]$j.stats.flaky; Failed = [int]$j.stats.unexpected; Skipped = [int]$j.stats.skipped; Flaky = [int]$j.stats.flaky; Fails = $fails }
}

# ---------------------------------------------------------------- suite runners
function Invoke-Dotnet([string]$Name, [string]$Project) {
  $dir = Join-Path $repo "src\api\tests\$Project"
  $out = Join-Path $logDir $Name
  $log = Join-Path $logDir "$Name.log"
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $r = Invoke-Proc 'dotnet' @('test', '-c', 'Release', '--logger', "trx;LogFileName=$Name.trx", '--results-directory', $out) $dir $log 1800
  $t = Read-Trx $out
  $note = ''
  $status = if ($r.TimedOut) { $note = 'timed out after 30 min'; 'FAIL' } elseif ($r.Exit -eq 0) { 'PASS' } else { 'FAIL' }
  if ($status -eq 'FAIL' -and -not $note) { $note = if ($t.Passed + $t.Failed -eq 0) { 'no result file: ' + (Get-Tail $log) } else { 'see failed tests' } }
  Add-Result $Name $status $t.Passed $t.Failed $t.Skipped $sw.Elapsed.TotalSeconds $note ($t.Names | Select-Object -First 25)
}

function Invoke-WebCmd([string]$Name, [string[]]$NpmArgs) {
  $log = Join-Path $logDir "$Name.log"
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $r = Invoke-Proc 'npm.cmd' $NpmArgs $web $log 900
  $text = Hide-Secrets ((Get-Content $log, "$log.err" -Raw -ErrorAction SilentlyContinue) -join "`n")
  $p = 0; $f = 0; $s = 0; $note = ''
  if ($Name -eq 'web-vitest') {
    if ($text -match 'Tests\s+(?:(\d+) failed \| )?(\d+) passed(?: \| (\d+) skipped)?') { $f = [int]$Matches[1]; $p = [int]$Matches[2]; $s = [int]$Matches[3] }
  } elseif ($Name -eq 'web-lint') {
    if ($text -match '(\d+) problems? \((\d+) errors?') { $f = [int]$Matches[2] }
  } else {
    $f = ([regex]::Matches($text, 'error TS\d+')).Count
  }
  $status = if ($r.TimedOut) { $note = 'timed out'; 'FAIL' } elseif ($r.Exit -eq 0) { 'PASS' } else { 'FAIL' }
  $fails = @()
  if ($status -eq 'FAIL') {
    $errLines = ($text -split "`n") | Where-Object { $_ -match 'error|FAIL|✗|×' } | Select-Object -First 8
    $fails = @($errLines | ForEach-Object { $_.Trim() })
    if (-not $note) { $note = 'exit ' + $r.Exit }
  }
  Add-Result $Name $status $p $f $s $sw.Elapsed.TotalSeconds $note $fails
}

function Invoke-Smoke {
  $log = Join-Path $logDir 'smoke.log'
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $r = Invoke-Proc 'pwsh' @('-NoProfile', '-File', (Join-Path $repo 'scripts\smoke.ps1'), '-Environment', 'staging', '-LogDir', (Join-Path $logDir 'smoke')) $repo $log 1200
  $text = Hide-Secrets ((Get-Content $log -Raw -ErrorAction SilentlyContinue))
  $p = ([regex]::Matches($text, '(?m)^\[PASS\]')).Count; $f = ([regex]::Matches($text, '(?m)^\[FAIL\]')).Count; $s = ([regex]::Matches($text, '(?m)^\[SKIP\]')).Count
  $fails = @(($text -split "`n") | Where-Object { $_ -match '^\[FAIL\]' } | ForEach-Object { $_.Trim() } | Select-Object -First 20)
  $status = if ($r.TimedOut) { 'FAIL' } elseif ($r.Exit -eq 0 -and $f -eq 0) { 'PASS' } else { 'FAIL' }
  $note = if ($r.TimedOut) { 'timed out' } elseif ($status -eq 'FAIL' -and $f -eq 0) { 'no PASS/FAIL lines: ' + (Get-Tail $log) } else { 'SKIP = manual/mobile cases' }
  Add-Result 'smoke' $status $p $f $s $sw.Elapsed.TotalSeconds $note $fails
}

function Invoke-Playwright([string]$Name, [string[]]$Files, [string[]]$Runner, [int]$TimeoutSec) {
  $log = Join-Path $logDir "$Name.log"
  $json = Join-Path $logDir "$Name.json"
  if (Test-Path $json) { Remove-Item $json -Force }
  $env:PLAYWRIGHT_JSON_OUTPUT_NAME = $json
  $sw = [Diagnostics.Stopwatch]::StartNew()
  try { $r = Invoke-Proc 'node' ($Runner + $Files + @('--reporter=json')) $web $log $TimeoutSec }
  finally { Remove-Item Env:\PLAYWRIGHT_JSON_OUTPUT_NAME -ErrorAction SilentlyContinue }
  if (-not (Test-Path $json)) {
    Add-Result $Name 'FAIL' 0 0 0 $sw.Elapsed.TotalSeconds ($(if ($r.TimedOut) { 'timed out, no result file' } else { 'no result file: ' + (Get-Tail $log) })) @()
    return
  }
  $x = Read-Playwright $json
  $status = if ($x.Failed -eq 0 -and -not $r.TimedOut -and $r.Exit -eq 0) { 'PASS' } else { 'FAIL' }
  $note = "AR + EN, Chromium headless, $($Files.Count) spec files"
  if ($x.Flaky) { $note += "; $($x.Flaky) flaky (passed on retry)" }
  if ($r.TimedOut) { $note = 'timed out; partial results' }
  elseif ($status -eq 'FAIL' -and $x.Failed -eq 0) { $note = 'exit ' + $r.Exit + ': ' + (Get-Tail $log) }
  Add-Result $Name $status $x.Passed $x.Failed $x.Skipped $sw.Elapsed.TotalSeconds $note ($x.Fails | Select-Object -First 30)
}

function Invoke-K6 {
  $log = Join-Path $logDir 'k6.log'
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $data = Join-Path $logDir 'k6-seed.json'
  $tmpFiles.Add($data)
  $env:QA_LOAD_OUT = $data
  try { $s = Invoke-Proc 'node' @('tests/load/seed.mjs') $repo (Join-Path $logDir 'k6-seed.log') 900 }
  finally { Remove-Item Env:\QA_LOAD_OUT -ErrorAction SilentlyContinue }
  if ($s.Exit -ne 0 -or -not (Test-Path $data)) {
    Add-Result 'k6' 'FAIL' 0 0 0 $sw.Elapsed.TotalSeconds ('seed failed: ' + (Get-Tail (Join-Path $logDir 'k6-seed.log'))) @()
    return
  }
  $r = Invoke-Proc 'k6' @('run', '-e', "DATA=$data", '-e', "API=$($K6Api.TrimEnd('/'))", '-e', "PROFILE=$K6Profile", 'tests/load/main-flows.js') $repo $log 1500
  $text = Hide-Secrets ((Get-Content $log -Raw -ErrorAction SilentlyContinue))
  $ok = ([regex]::Matches($text, '(?m)^\s*(?:✓|√)')).Count; $bad = ([regex]::Matches($text, '(?m)^\s*(?:✗|×)')).Count
  $lines = @(($text -split "`n") | Where-Object { $_ -match 'http_req_duration|http_req_failed|http_reqs|iterations' } | ForEach-Object { $_.Trim() } | Select-Object -First 6)
  $status = if ($r.TimedOut) { 'FAIL' } elseif ($r.Exit -eq 0) { 'PASS' } else { 'FAIL' }
  Add-Result 'k6' $status $ok $bad 0 $sw.Elapsed.TotalSeconds "profile $K6Profile on $K6Api; counts = thresholds/checks met / missed" ($(if ($status -eq 'FAIL') { $lines } else { @() }))
}

function Invoke-Mobile {
  $log = Join-Path $logDir 'mobile.log'
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $r = Invoke-Proc 'pwsh' @('-NoProfile', '-File', (Join-Path $repo 'scripts\mobile-e2e.ps1')) $repo $log 3600
  $rep = Join-Path $repo ("docs\testing\runs\mobile-{0}.md" -f (Get-Date -Format 'yyyy-MM-dd'))
  $p = 0; $f = 0
  if (Test-Path $rep) { $t = Get-Content $rep -Raw; $p = ([regex]::Matches($t, '\| PASS \|')).Count; $f = ([regex]::Matches($t, '\| FAIL \|')).Count }
  $status = if ($r.TimedOut) { 'FAIL' } elseif ($r.Exit -eq 0) { 'PASS' } else { 'FAIL' }
  $note = "counts = devices (Android, iPhone); details in docs/testing/runs/mobile-<date>.md"
  if ($r.TimedOut) { $note = 'timed out' } elseif ($status -eq 'FAIL' -and $f -eq 0) { $note = 'exit ' + $r.Exit + ': ' + (Get-Tail $log) }
  Add-Result 'mobile' $status $p $f 0 $sw.Elapsed.TotalSeconds $note @()
}

# ---------------------------------------------------------------- run
$started = Get-Date
try {
  foreach ($name in $all) {
    $why = Test-Wanted $name
    if (-not $why -and $name -eq 'k6' -and -not $K6) { $why = 'only with -K6 (load test, staging only)' }
    if (-not $why -and $name -eq 'mobile' -and $SkipMobile) { $why = '-SkipMobile' }
    if ($why) { Add-Result $name 'SKIP' 0 0 0 0 $why; continue }
    Write-Host "== $name" -ForegroundColor Cyan
    try {
      switch ($name) {
        'api-unit' { Invoke-Dotnet $name 'Platform.UnitTests' }
        'api-arch' { Invoke-Dotnet $name 'Platform.ArchitectureTests' }
        'api-integration' { Invoke-Dotnet $name 'Platform.IntegrationTests' }
        'web-typecheck' { Invoke-WebCmd $name @('run', 'typecheck') }
        'web-lint' { Invoke-WebCmd $name @('run', 'lint') }
        'web-vitest' { Invoke-WebCmd $name @('run', 'test') }
        'smoke' {
          $down = Test-Staging
          if ($down) { Add-Result $name 'SKIP' 0 0 0 0 $down } else { Invoke-Smoke }
        }
        'browser' {
          $down = Test-Staging
          if ($down) { Add-Result $name 'SKIP' 0 0 0 0 $down; break }
          $files = Get-ChildItem (Join-Path $web 'e2e') -Filter *.spec.ts | Where-Object { $_.Name -notin 'tmp-probe.spec.ts', 'b5-a11y.spec.ts' } | ForEach-Object { 'e2e/' + $_.Name }
          if (-not $files) { Add-Result $name 'SKIP' 0 0 0 0 'no browser specs found'; break }
          Invoke-Playwright $name $files @('scripts/e2e.mjs', 'staging') 3600
        }
        'uat' {
          $uatDir = Join-Path $web 'e2e\uat'
          $files = @(Get-ChildItem $uatDir -Filter *.spec.ts -ErrorAction SilentlyContinue |
              Where-Object { $_.Name -notmatch '^(t14-probe.*|probe|survey|client-probe|cleanup)\.spec\.ts$' } | ForEach-Object { 'e2e/uat/' + $_.Name })
          $accounts = Join-Path $env:LOCALAPPDATA 'dsr\uat\uat-accounts.md'
          $down = Test-Staging
          if (-not $files) { Add-Result $name 'SKIP' 0 0 0 0 'no UAT suites in src/web/e2e/uat yet' }
          elseif ($down) { Add-Result $name 'SKIP' 0 0 0 0 $down }
          elseif (-not (Test-Path $accounts)) { Add-Result $name 'SKIP' 0 0 0 0 'UAT accounts file missing (%LOCALAPPDATA%\dsr\uat\uat-accounts.md; run scripts/uat-seed.ps1)' }
          elseif (-not $tsKey) { Add-Result $name 'SKIP' 0 0 0 0 'test-support key missing (DSR_TEST_SUPPORT_KEY or %LOCALAPPDATA%\dsr\secrets\test-support-key.txt)' }
          else { Invoke-Playwright $name $files @('scripts/uat-run.mjs') 5400 }
        }
        'k6' {
          $down = Test-Staging
          if ($down) { Add-Result $name 'SKIP' 0 0 0 0 $down }
          elseif (-not (Get-Command k6 -ErrorAction SilentlyContinue)) { Add-Result $name 'SKIP' 0 0 0 0 'k6 not installed (choco install k6 -y)' }
          else { Invoke-K6 }
        }
        'mobile' {
          if (-not (Test-Path (Join-Path $env:LOCALAPPDATA 'dsr\secrets\test-support-key.txt'))) { Add-Result $name 'SKIP' 0 0 0 0 'test-support key file missing' }
          elseif (-not (Test-Path (Join-Path $env:LOCALAPPDATA 'dsr\uat\uat-accounts.md'))) { Add-Result $name 'SKIP' 0 0 0 0 'UAT accounts file missing' }
          else { Invoke-Mobile }
        }
      }
    } catch {
      Add-Result $name 'FAIL' 0 0 0 0 ('runner error: ' + (Hide-Secrets $_.Exception.Message))
    }
  }
}
finally {
  foreach ($p in $procs) { try { if (-not $p.HasExited) { & taskkill /PID $p.Id /T /F 2>&1 | Out-Null } } catch { } }
  foreach ($f in $tmpFiles) { Remove-Item $f -Force -ErrorAction SilentlyContinue }
}

# provider-dependent checks: always listed as SKIP
$secretDir = Join-Path $env:LOCALAPPDATA 'dsr\secrets'
$providers = @(
  @('push (Firebase/FCM)', 'firebase*', 'no Firebase project/keys yet (client sets it up)'),
  @('Apple / Google sign-in', 'apple*,google*', 'no Apple/Google sign-in projects yet'),
  @('SMS OTP (Msegat)', 'msegat*', 'no Msegat key yet; dev SMS sender is used on staging'),
  @('real email provider', 'email-provider*,smtp*', 'no email provider chosen yet; dev outbox is used on staging')
)
$provRows = foreach ($p in $providers) {
  $present = $false
  foreach ($pat in $p[1].Split(',')) { if (Get-ChildItem $secretDir -Filter $pat -ErrorAction SilentlyContinue) { $present = $true } }
  [pscustomobject]@{ Name = $p[0]; Reason = $(if ($present) { 'key file present, but no automated provider suite exists yet' } else { $p[2] }) }
}

# ---------------------------------------------------------------- report
$total = [int]((Get-Date) - $started).TotalSeconds
$nPass = @($results | Where-Object Status -eq 'PASS').Count; $nFail = @($results | Where-Object Status -eq 'FAIL').Count; $nSkip = @($results | Where-Object Status -eq 'SKIP').Count
$fmt = { param($s) if ($s -ge 60) { '{0}m {1:00}s' -f [int][math]::Floor($s / 60), [int]($s % 60) } else { '{0:N0}s' -f $s } }
$md = [System.Collections.Generic.List[string]]::new()
$md.Add("# Test run $stamp"); $md.Add('')
$md.Add("Started $($started.ToString('yyyy-MM-dd HH:mm')), total $(& $fmt $total). Command: ``scripts/test-all.ps1``" +
  $(if ($Only) { " -Only $($Only -join ',')" }) + $(if ($Skip) { " -Skip $($Skip -join ',')" }) + $(if ($K6) { " -K6 -K6Profile $K6Profile" }) + $(if ($SkipMobile) { ' -SkipMobile' }))
$md.Add("Environment: staging API $StagingApi, web $StagingWeb (local server). No secrets in this file; raw logs stay outside the repo.")
$md.Add(''); $md.Add("**Result: $nPass PASS, $nFail FAIL, $nSkip SKIP.**"); $md.Add('')
$md.Add('| Suite | Result | Passed | Failed | Skipped | Duration | Note |'); $md.Add('|---|---|---|---|---|---|---|')
foreach ($r in $results) { $md.Add("| $($r.Name) | $($r.Status) | $($r.Passed) | $($r.Failed) | $($r.Skipped) | $(& $fmt $r.Secs) | $(($r.Note -replace '\|', '/')) |") }
$failed = @($results | Where-Object Status -eq 'FAIL')
$md.Add(''); $md.Add('## Failures'); $md.Add('')
if (-not $failed) { $md.Add('None.') }
foreach ($r in $failed) {
  $md.Add("### $($r.Name)"); $md.Add('')
  $md.Add("Cause: $(($r.Note -replace '\|', '/'))"); $md.Add('')
  foreach ($f in $r.Fails) { $md.Add("- ``$((Hide-Secrets $f) -replace '`', "'")``") }
  $md.Add('')
}
$md.Add('## Skipped'); $md.Add('')
foreach ($r in ($results | Where-Object Status -eq 'SKIP')) { $md.Add("- **$($r.Name)**: $($r.Note)") }
foreach ($p in $provRows) { $md.Add("- **$($p.Name)**: $($p.Reason)") }
$md.Add(''); $md.Add('## Known failures'); $md.Add(''); $md.Add('_(none recorded)_')
Set-Content -Path $reportPath -Value $md -Encoding utf8
Write-Host "Report: $reportPath  ($nPass pass, $nFail fail, $nSkip skip)"
if ($nFail -gt 0) { exit 1 }
