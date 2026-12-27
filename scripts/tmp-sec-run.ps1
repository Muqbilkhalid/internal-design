# Temporary runner for scripts/security-checks.mjs (sets a fresh staging admin password in memory only). Delete after use.
. (Join-Path $PSScriptRoot '_env.ps1')
$e = Get-DsrEnvironment staging
$pw = 'Qa!' + [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(15)).Replace('+','x').Replace('/','y').Replace('=','z') + 'aZ9'
$null = Invoke-DbTool $e @('set-password', '--email', 'admin@dsr.local') @{ DSR_NEW_PASSWORD = $pw }
$env:QA_ADMIN_PASSWORD = $pw
$env:QA_OUT = Join-Path $env:TEMP 'sec-rows.md'
node (Join-Path $PSScriptRoot 'security-checks.mjs') 2>&1 | Tee-Object -FilePath (Join-Path $env:TEMP 'sec-run.txt')
