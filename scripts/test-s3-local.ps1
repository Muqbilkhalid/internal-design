<#
  Runs the S3 storage integration test against a local S3-compatible server (no Docker).
  MinIO's community binaries are no longer served (HTTP 410, project archived), so this uses
  versitygw (https://github.com/versity/versitygw, Apache-2.0) with its POSIX backend.
  - The binary lives in %LOCALAPPDATA%\dsr\tools\versitygw (outside the repo); data in the same folder.
  - Access/secret keys are random per run, passed only through environment variables of this process tree.
  - The gateway listens on 127.0.0.1:9100 and is always stopped at the end.
  Usage: pwsh -NoProfile -File scripts/test-s3-local.ps1
#>
$ErrorActionPreference = 'Stop'
$version = 'v1.12.0'
$root = Join-Path $env:LOCALAPPDATA 'dsr\tools\versitygw'
$exe = Join-Path $root 'versitygw.exe'
New-Item -ItemType Directory -Force $root | Out-Null
if (-not (Test-Path $exe)) {
    $zip = Join-Path $root "versitygw_$version.zip"
    Invoke-WebRequest -Uri "https://github.com/versity/versitygw/releases/download/$version/versitygw_${version}_Windows_x86_64.zip" -OutFile $zip -TimeoutSec 600
    $unpack = Join-Path $root 'unpack'
    Expand-Archive -Path $zip -DestinationPath $unpack -Force
    $found = Get-ChildItem $unpack -Recurse -Filter 'versitygw.exe' | Select-Object -First 1
    if (-not $found) { throw 'versitygw.exe not found in the release archive' }
    Move-Item $found.FullName $exe
    Remove-Item $unpack -Recurse -Force
    Remove-Item $zip -Force
}

$rnd = { -join ((48..57 + 97..122) | Get-Random -Count 24 | ForEach-Object { [char]$_ }) }
$access = 'dsr' + (& $rnd).Substring(0, 8)
$secret = & $rnd
$data = Join-Path $root 'data'
$meta = Join-Path $root 'meta'   # Windows has no xattrs: keep object metadata in sidecar files
New-Item -ItemType Directory -Force $data, $meta | Out-Null
$proc = $null
try {
    $proc = Start-Process -FilePath $exe -ArgumentList @('--access', $access, '--secret', $secret, '--port', '127.0.0.1:9100', 'posix', '--sidecar', $meta, $data) -PassThru -WindowStyle Hidden
    $ready = $false
    foreach ($i in 1..30) {
        try { $c = New-Object Net.Sockets.TcpClient; $c.Connect('127.0.0.1', 9100); $c.Close(); $ready = $true; break } catch { Start-Sleep -Seconds 1 }
    }
    if (-not $ready) { throw 'versitygw did not start' }

    $env:DSR_S3_TEST_URL = 'http://127.0.0.1:9100'
    $env:DSR_S3_TEST_ACCESS = $access
    $env:DSR_S3_TEST_SECRET = $secret
    $env:DSR_S3_TEST_BUCKET = 'dsr-it'
    $repo = Split-Path -Parent $PSScriptRoot
    dotnet test (Join-Path $repo 'src\api\tests\Platform.UnitTests') --filter 'FullyQualifiedName~S3FileStorageIntegrationTests' -v n
    $code = $LASTEXITCODE
}
finally {
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
    Get-Process -Name versitygw -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 2   # let the process exit before the check below
    Remove-Item Env:DSR_S3_TEST_ACCESS, Env:DSR_S3_TEST_SECRET -ErrorAction SilentlyContinue
    if (Get-Process -Name versitygw -ErrorAction SilentlyContinue) { Write-Warning 'versitygw still running' } else { Write-Host 'S3 gateway stopped.' }
}
exit $code
