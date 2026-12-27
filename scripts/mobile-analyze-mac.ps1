<#
.SYNOPSIS  Syncs src/mobile to the Mac (same items as mobile-e2e.ps1) and runs `flutter analyze` there. Read-only for the repo.
#>
param([string]$Mac = 'ci-agent@100.125.255.16', [string]$Path = 'lib integration_test')
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\mobile'
$remote = '~/masar/mobile'
& ssh -o BatchMode=yes $Mac "mkdir -p $remote && cd $remote && rm -rf integration_test lib test"
foreach ($i in 'lib', 'test', 'integration_test', 'ios', 'android', 'env', 'assets', 'pubspec.yaml', 'pubspec.lock', 'analysis_options.yaml') {
  $p = Join-Path $src $i
  if (Test-Path $p) { & scp -o BatchMode=yes -r -q $p "${Mac}:$remote/" }
}
& ssh -o BatchMode=yes $Mac "cd $remote && ~/development/flutter/bin/flutter pub get >/dev/null 2>&1; ~/development/flutter/bin/flutter analyze $Path 2>&1 | tail -60"
