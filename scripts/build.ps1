#!/usr/bin/env pwsh
<#
.SYNOPSIS  Restore, format/lint and build the apps (replaces CI until go-live). Owner: Tech Lead.
.EXAMPLE   pwsh scripts/build.ps1                 # all apps, Release
.EXAMPLE   pwsh scripts/build.ps1 -App web
#>
param(
  [ValidateSet('all', 'api', 'web', 'mobile')] [string]$App = 'all',
  [ValidateSet('Debug', 'Release')] [string]$Configuration = 'Release',
  [switch]$NoSummaryExit   # used by check.ps1
)
. (Join-Path $PSScriptRoot '_common.ps1')

foreach ($name in (Resolve-Apps $App)) {
  if (-not (Test-AppReady $name)) { continue }
  $dir = $Apps[$name].Path
  switch ($name) {
    'api' {
      $restoreArgs = @('restore')
      if (Get-ChildItem -Path $dir -Filter 'packages.lock.json' -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1) {
        $restoreArgs += '--locked-mode'
      }
      Invoke-Step $name 'restore' $dir 'dotnet' $restoreArgs
      Invoke-Step $name 'format'  $dir 'dotnet' @('format', 'whitespace', '--verify-no-changes', '--no-restore')
      Invoke-Step $name 'build'   $dir 'dotnet' @('build', '-c', $Configuration, '--no-restore', '-warnaserror')
    }
    'web' {
      Invoke-Step $name 'install' $dir 'npm' @('ci', '--no-audit', '--no-fund')
      foreach ($s in 'lint', 'typecheck') {
        if (Test-NpmScript $dir $s) { Invoke-Step $name $s $dir 'npm' @('run', $s) }
        else { Add-Result $name $s 'FAIL' "package.json has no '$s' script (required by scripts/README.md)" }
      }
      Invoke-Step $name 'build' $dir 'npm' @('run', 'build')
    }
    'mobile' {
      Invoke-Step $name 'pub get' $dir 'flutter' @('pub', 'get', '--enforce-lockfile')
      Invoke-Step $name 'format'  $dir 'dart'    @('format', '--output=none', '--set-exit-if-changed', 'lib', 'test')
      Invoke-Step $name 'analyze' $dir 'flutter' @('analyze', '--fatal-infos')
      # Compile check without signing; store builds are prepared in the release phase.
      $apkArgs = @('build', 'apk', '--debug')
      if (Test-Path (Join-Path $dir 'env/dev.example.json')) { $apkArgs += '--dart-define-from-file=env/dev.example.json' }
      Invoke-Step $name 'build'   $dir 'flutter' $apkArgs
    }
  }
}
if (-not $NoSummaryExit) { Complete-Run 'Build' }
