<#
  Tries the one-off local-disk -> S3 copy (DbTool 'storage-copy') against a local S3 gateway (versitygw, no Docker).
  - versitygw.exe from %LOCALAPPDATA%\dsr\tools\versitygw (see scripts/test-s3-local.ps1 for the download); data in the same folder.
  - Random access/secret keys per run, only in environment variables of this process tree.
  - Reads the DEV database (SELECT on app.files as the app role) and the dev uploads folder; nothing is deleted or changed there.
  - Runs: dry run, real copy (--create-bucket), then a second dry run that must report 0 left to copy.
  - The gateway is always stopped at the end.
  Usage: pwsh -NoProfile -File scripts/test-storage-copy.ps1
#>
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:LOCALAPPDATA 'dsr\tools\versitygw'
$exe = Join-Path $root 'versitygw.exe'
if (-not (Test-Path $exe)) { throw "versitygw.exe not found in $root; run scripts/test-s3-local.ps1 once first" }

$rnd = { -join ((48..57 + 97..122) | Get-Random -Count 24 | ForEach-Object { [char]$_ }) }
$access = 'dsr' + (& $rnd).Substring(0, 8)
$secret = & $rnd
$data = Join-Path $root 'copy-data'
$meta = Join-Path $root 'copy-meta'
New-Item -ItemType Directory -Force $data, $meta | Out-Null
$repo = Split-Path -Parent $PSScriptRoot
$tool = Join-Path $repo 'src\api\tools\Platform.DbTool'
$proc = $null
$code = 1
try {
    $proc = Start-Process -FilePath $exe -ArgumentList @('--access', $access, '--secret', $secret, '--port', '127.0.0.1:9100', 'posix', '--sidecar', $meta, $data) -PassThru -WindowStyle Hidden
    $ready = $false
    foreach ($i in 1..30) {
        try { $c = New-Object Net.Sockets.TcpClient; $c.Connect('127.0.0.1', 9100); $c.Close(); $ready = $true; break } catch { Start-Sleep -Seconds 1 }
    }
    if (-not $ready) { throw 'versitygw did not start' }

    $env:Storage__Provider = 'S3'
    $env:Storage__S3__ServiceUrl = 'http://127.0.0.1:9100'
    $env:Storage__S3__Bucket = 'dsr-copy-test'
    $env:Storage__S3__AccessKey = $access
    $env:Storage__S3__SecretKey = $secret
    $env:Storage__S3__ServerSideEncryption = 'None'   # the local gateway has no KMS
    # Storage__LocalRootPath is not set: the default dev uploads folder (%LOCALAPPDATA%\Platform\uploads\Development) is used.

    dotnet build $tool -v q | Out-Null
    Write-Host '--- 1. dry run ---'
    dotnet run --project $tool --no-build -- storage-copy --dry-run
    if ($LASTEXITCODE -ne 0) { throw "dry run failed ($LASTEXITCODE)" }
    Write-Host '--- 2. real copy ---'
    dotnet run --project $tool --no-build -- storage-copy --create-bucket
    if ($LASTEXITCODE -ne 0) { throw "copy failed ($LASTEXITCODE)" }
    Write-Host '--- 3. dry run again (expect: would copy 0) ---'
    dotnet run --project $tool --no-build -- storage-copy --dry-run
    $code = $LASTEXITCODE
}
finally {
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
    Get-Process -Name versitygw -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 2   # let the process exit before the check below
    Remove-Item Env:Storage__Provider, Env:Storage__S3__ServiceUrl, Env:Storage__S3__Bucket, Env:Storage__S3__AccessKey, Env:Storage__S3__SecretKey, Env:Storage__S3__ServerSideEncryption -ErrorAction SilentlyContinue
    if (Get-Process -Name versitygw -ErrorAction SilentlyContinue) { Write-Warning 'versitygw still running' } else { Write-Host 'S3 gateway stopped.' }
}
exit $code
