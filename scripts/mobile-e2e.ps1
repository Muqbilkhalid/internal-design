<#
.SYNOPSIS
  Runs the Flutter integration_test suite on the client's Mac (Android emulator Pixel_Test, iOS simulator) from this server.
.DESCRIPTION
  1. scp src/mobile (no build/, .dart_tool/, ios/Pods) to ~/masar/mobile on the Mac
  2. reads the test-support key + the uat client account from %LOCALAPPDATA%\dsr\... and passes them ONLY on the ssh command line
     (nothing is written on the Mac or in the repo)
  3. boots the device(s) headless, runs `flutter test integration_test/<suite>_test.dart -d <id> --dart-define=...`
  4. writes docs/testing/runs/mobile-<date>.md (no secrets) and copies pubspec.lock back
  5. ALWAYS shuts down the emulator and simulators (finally)
.PARAMETER Devices  android, iphone-se, iphone, ipad, ipad-landscape (iPad window turned sideways), large-text (iPhone with text scale 1.5); comma list ok
.PARAMETER Suite    smoke, auth, profile, projects (file integration_test/<Suite>_test.dart), a comma list, or all;
                    also google_button, apple_button, google_signin (full Google sign-in, Android, real account)
.NOTES    Protected devices: never erases/resets/recreates Pixel_Test or the simulators (guard in Invoke-Mac).
.PARAMETER Mac      ssh target
#>
param(
  [string[]]$Devices = @('android', 'iphone'),
  [string[]]$Suite = @('smoke'),
  [string]$IpadName = 'iPad Pro 11-inch (M5)',
  [string]$ClientPhone = '+966500000099',   # staging test phone (docs/operations/environments.md 9a), not a real line
  [string]$ClientPhone2 = '',               # optional second fake phone (lock suite re-auth test); pre-register it first
  [string]$Mac = 'ci-agent@100.125.255.16',
  [string]$ApiBaseUrl = 'http://100.123.153.8:5300',
  [string]$ClientEmail = 'uat-client-en@dsr.local',   # a uat- client; the password is read from the uat accounts file
  [string]$IphoneName = 'iPhone 17 Pro',
  # Test builds only: copy google-services.json / GoogleService-Info.plist from %LOCALAPPDATA%\dsr\firebase\ to the Mac at
  # build time (never into the repo tree). Default on when the folder has them; -Firebase:$false turns it off.
  [switch]$Firebase = (Test-Path (Join-Path $env:LOCALAPPDATA 'dsr\firebase\google-services.json'))
)
$ErrorActionPreference = 'Stop'
$Devices = @($Devices | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$Suite = @($Suite | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
if ($Suite -contains 'all') { $Suite = @('smoke', 'auth', 'profile', 'projects') }
$repo = Split-Path $PSScriptRoot -Parent
$ssh = @('-o', 'BatchMode=yes')
$remote = '~/masar/mobile'
$flutter = '~/development/flutter/bin/flutter'
$sdkEnv = 'export ANDROID_HOME=$HOME/Library/Android/sdk; export PATH=$ANDROID_HOME/emulator:$ANDROID_HOME/platform-tools:$PATH;'

# --- secrets (never printed, never stored) ---
$keyFile = Join-Path $env:LOCALAPPDATA 'dsr\secrets\test-support-key.txt'
if (-not (Test-Path $keyFile)) { throw "Missing $keyFile (run scripts/deploy-api.ps1 once)" }
$tsKey = (Get-Content $keyFile -Raw).Trim()
$accounts = Join-Path $env:LOCALAPPDATA 'dsr\uat\uat-accounts.md'
if (-not (Test-Path $accounts)) { throw "Missing $accounts" }
$line = Select-String -Path $accounts -Pattern ([regex]::Escape($ClientEmail)) | Select-Object -First 1
if (-not $line) { throw "$ClientEmail not found in the uat accounts file" }
# expects a markdown table row: | email | password | ...
$cells = $line.Line.Split('|') | ForEach-Object { $_.Trim().Trim('`') } | Where-Object { $_ }
$clientPw = $cells[1]
if (-not $clientPw) { throw 'Could not read the password cell from the uat accounts file' }

$defines = "--dart-define=API_BASE_URL=$ApiBaseUrl --dart-define=TEST_SUPPORT_KEY=$tsKey --dart-define=E2E_CLIENT_EMAIL=$ClientEmail --dart-define=E2E_CLIENT_PASSWORD=$clientPw --dart-define=E2E_CLIENT_PHONE=$ClientPhone"
if ($ClientPhone2) { $defines += " --dart-define=E2E_CLIENT_PHONE_2=$ClientPhone2" }
# Apple sign-in audience = the bundle id (public, not a secret)
$defines += ' --dart-define=APPLE_CLIENT_ID=sa.masar.client'
# Google client ids come from the Firebase files (values are never printed): web client (type 3) -> serverClientId,
# CLIENT_ID in the plist -> iOS client id. They exist only when Google sign-in is enabled in the Firebase project.
$fbDir = Join-Path $env:LOCALAPPDATA 'dsr\firebase'
$reversedId = $null
if ($Firebase) {
  $gs = Join-Path $fbDir 'google-services.json'; $pl = Join-Path $fbDir 'GoogleService-Info.plist'
  if (-not ((Test-Path $gs) -and (Test-Path $pl))) { throw "-Firebase needs $gs and $pl" }
  $web = (Get-Content $gs -Raw | ConvertFrom-Json).client[0].oauth_client | Where-Object { $_.client_type -eq 3 } | Select-Object -First 1
  # Web OAuth client id (not a secret; same value as ExternalAuth:GoogleClientIds in appsettings.Staging/Development.json)
  $webClientId = if ($web) { $web.client_id } else { '265671805107-fljo9jt93os8slh7fkofi7ptd7t64qgv.apps.googleusercontent.com' }
  $defines += " --dart-define=GOOGLE_SERVER_CLIENT_ID=$webClientId"
  $plText = Get-Content $pl -Raw
  $m = [regex]::Match($plText, '<key>CLIENT_ID</key>\s*<string>([^<]+)')
  if ($m.Success) { $defines += " --dart-define=GOOGLE_IOS_CLIENT_ID=$($m.Groups[1].Value)" }
  $r = [regex]::Match($plText, '<key>REVERSED_CLIENT_ID</key>\s*<string>([^<]+)')
  if ($r.Success) { $reversedId = $r.Groups[1].Value }
  if (-not $web -and -not $m.Success) { Write-Warning 'Firebase files have no Google OAuth client ids: enable the Google provider in Firebase Auth and re-download them. Google sign-in stays "not configured".' }
}
$date = Get-Date -Format 'yyyy-MM-dd'
$report = Join-Path $repo "docs\testing\runs\mobile-$date.md"
New-Item -ItemType Directory -Force (Split-Path $report) | Out-Null
$rows = New-Object System.Collections.Generic.List[string]
$failed = $false

# PROTECTED DEVICES (client, 2026-12-27): Pixel_Test has a real Google account and the iPhone 17 Pro simulator a real
# Apple ID. This script must never erase, reset, delete or recreate a device: no `simctl erase/delete`, no AVD
# `-wipe-data`, no `avdmanager delete`, no removing *.avd / CoreSimulator device folders. Every Mac command passes
# this guard; shutting devices down (`simctl shutdown`, `adb emu kill`) is fine.
$forbidden = 'simctl\s+(erase|delete)|wipe-data|avdmanager\s+delete|\.avd\b.*\brm\b|\brm\b.*(\.avd|CoreSimulator)'
function Invoke-Mac([string]$cmd) {
  if ($cmd -match $forbidden) { throw "Refused: the command would erase/reset a protected device" }
  & ssh @ssh $Mac $cmd 2>&1
}

try {
  $freeGb = [int]((Invoke-Mac "df -g ~ | tail -1 | awk '{print `$4}'" | Select-Object -Last 1).ToString().Trim())
  if ($freeGb -lt 15) { throw "Mac has only $freeGb GB free; the Android emulator + builds need >= 15 GB" }
  Write-Host '== sync src/mobile -> Mac'
  $src = Join-Path $repo 'src\mobile'
  $items = 'lib', 'test', 'integration_test', 'ios', 'android', 'env', 'assets', 'pubspec.yaml', 'pubspec.lock', 'analysis_options.yaml'
  Invoke-Mac "mkdir -p $remote && cd $remote && rm -rf integration_test lib test" | Out-Null
  foreach ($i in $items) {
    $p = Join-Path $src $i
    if (Test-Path $p) { & scp -o BatchMode=yes -r -q $p "${Mac}:$remote/" }
  }

  if (-not $Firebase) { Invoke-Mac "rm -f $remote/android/app/google-services.json $remote/ios/Runner/GoogleService-Info.plist" | Out-Null }
  if ($Firebase) {
    Write-Host '== Firebase test config -> Mac (not in the repo)'
    & scp -o BatchMode=yes -q (Join-Path $fbDir 'google-services.json') "${Mac}:$remote/android/app/google-services.json"
    & scp -o BatchMode=yes -q (Join-Path $fbDir 'GoogleService-Info.plist') "${Mac}:$remote/ios/Runner/GoogleService-Info.plist"
    if ($reversedId) {
      # Google sign-in on iOS returns through the reversed client id URL scheme (added to the Mac copy of Info.plist only)
      $pb = '/usr/libexec/PlistBuddy'
      foreach ($plist in 'Info.plist', 'Info-Debug.plist') {
        $f = "$remote/ios/Runner/$plist"
        Invoke-Mac "$pb -c 'Delete :CFBundleURLTypes' $f 2>/dev/null; $pb -c 'Add :CFBundleURLTypes array' -c 'Add :CFBundleURLTypes:0 dict' -c 'Add :CFBundleURLTypes:0:CFBundleURLSchemes array' -c 'Add :CFBundleURLTypes:0:CFBundleURLSchemes:0 string $reversedId' $f" | Out-Null
      }
    }
  }
  Invoke-Mac "cd $remote && $flutter pub get" | Out-Null

  # Keep the Mac awake for the whole run (it went offline mid-run once); stopped in finally.
  Invoke-Mac "pkill -x caffeinate; (nohup caffeinate -dimsu > /dev/null 2>&1 &); echo awake" | Out-Null

  # Boots an iOS simulator by name (creating the iPhone SE type when this Xcode has none) and returns its udid.
  function Get-Simulator([string]$name, [string]$deviceType) {
    $find = "xcrun simctl list devices available | grep -F '    $name (' | head -1 | sed -E 's/.*\(([0-9A-F-]{36})\).*/\1/'"
    $udid = "$(Invoke-Mac $find | Select-Object -First 1)".Trim()
    if (-not $udid -and $deviceType) {
      $rt = (Invoke-Mac "xcrun simctl list runtimes | grep -o 'com.apple.CoreSimulator.SimRuntime.iOS-[0-9-]*' | tail -1" | Select-Object -First 1).ToString().Trim()
      $udid = (Invoke-Mac "xcrun simctl create '$name' $deviceType $rt" | Select-Object -Last 1).ToString().Trim()
    }
    if (-not $udid) { throw "Simulator '$name' not found" }
    Invoke-Mac "xcrun simctl boot $udid || true; xcrun simctl bootstatus $udid -b" | Out-Null
    return $udid
  }

  foreach ($d in $Devices) {
    $target = $null; $extra = ''; $pre = ''
    switch ($d) {
      'android' {
        Write-Host '== Android: boot Pixel_Test headless'
        $boot = Invoke-Mac "$sdkEnv (nohup emulator -avd Pixel_Test -no-window -no-audio -no-boot-anim -no-snapshot > /tmp/emu.log 2>&1 &) ; for i in `$(seq 1 100); do grep -q FATAL /tmp/emu.log && { grep FATAL /tmp/emu.log; exit 3; }; [ `"`$(adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')`" = 1 ] && { echo booted; exit 0; }; sleep 3; done; echo 'boot timeout'; exit 4"
        if (($boot | Out-String) -notmatch 'booted') { throw "Pixel_Test did not boot: $($boot | Out-String)" }
        # 2027-01-01: flutter sometimes did not see the booted emulator ("No supported devices") -> wait until adb lists it as "device".
        Invoke-Mac "$sdkEnv adb wait-for-device; for i in `$(seq 1 30); do adb devices | grep -q 'emulator-5554.*device' && break; sleep 2; done; sleep 5; adb devices" | Out-Host
        $target = 'emulator-5554'; $pre = $sdkEnv
      }
      'iphone'     { Write-Host "== iOS: boot $IphoneName"; $target = Get-Simulator $IphoneName $null }
      'iphone-se'  { Write-Host '== iOS: boot iPhone SE (3rd generation)'; $target = Get-Simulator 'iPhone SE (3rd generation)' 'com.apple.CoreSimulator.SimDeviceType.iPhone-SE-3rd-generation' }
      'ipad'       { Write-Host "== iOS: boot $IpadName"; $target = Get-Simulator $IpadName $null }
      'ipad-landscape' { Write-Host "== iOS: boot $IpadName (landscape)"; $target = Get-Simulator $IpadName $null; $extra = ' --dart-define=E2E_ORIENTATION=landscape' }
      'large-text' { Write-Host "== iOS: boot $IphoneName (text scale 1.5)"; $target = Get-Simulator $IphoneName $null; $extra = ' --dart-define=E2E_TEXT_SCALE=1.5' }
      default { throw "Unknown device '$d' (android, iphone-se, iphone, ipad, ipad-landscape, large-text)" }
    }
    if ($Suite -contains 'apple_signin' -and $d -ne 'android') {
      # A person must confirm Apple's sheet: show the booted device in the Mac's GUI session. Xcode 27 ships
      # DeviceHub.app instead of Simulator.app (2026-12-27); older Xcodes still have Simulator.
      Invoke-Mac "open -a /Applications/Xcode.app/Contents/Applications/DeviceHub.app --args -CurrentDeviceUDID $target 2>/dev/null || open -a Simulator --args -CurrentDeviceUDID $target" | Out-Null
    }
    foreach ($s in $Suite) {
      $file = "integration_test/${s}_test.dart"
      Write-Host "== $d : flutter test $file"
      $tapper = ''
      if ($s -eq 'google_signin' -and $d -eq 'android') {
        # Google's account picker is not a Flutter screen: a helper taps the signed-in account (prints no personal data).
        & scp -o BatchMode=yes -q (Join-Path $PSScriptRoot 'mac\google-picker-tapper.py') "${Mac}:/tmp/google-picker-tapper.py"
        $tapper = "(nohup python3 /tmp/google-picker-tapper.py 600 > /tmp/tapper.log 2>&1 &) ; "
      }
      $log = Invoke-Mac "$pre $tapper cd $remote && $flutter test $file -d $target $defines$extra"
      $code = $LASTEXITCODE
      if ($tapper) { $log += Invoke-Mac "pkill -f google-picker-tapper.py; cat /tmp/tapper.log; rm -f /tmp/tapper.log /tmp/google-picker-tapper.py" }
      $text = ($log | Out-String)
      $text = $text.Replace($tsKey, '***').Replace($clientPw, '***')
      $ok = ($code -eq 0) -and ($text -match 'All tests passed')
      if (-not $ok) { $failed = $true }
      $lines = $text -split "`n" | Where-Object { $_.Trim() -and $_ -notmatch '^[ظـ\s]{20,}' }
      Set-Content -Path (Join-Path $env:TEMP "mobile-e2e-$d-$s.log") -Value $lines
      # Full failure detail without the progress lines, next to the report (secrets already replaced above).
      $logDir = Join-Path (Split-Path $report -Parent) 'logs'
      New-Item -ItemType Directory -Force $logDir | Out-Null
      Set-Content -Path (Join-Path $logDir "mobile-$date-$d-$s.log") -Value ($lines | Where-Object { $_ -notmatch '^\d\d:\d\d \+\d+' -and $_ -notmatch '^\s+\S+ \d+\.\d+\.\d+ \(' } | ForEach-Object { $_.Trim() })
      $passed = ([regex]::Matches($text, '\d\d:\d\d \+(\d{1,3})\b') | ForEach-Object { [int]$_.Groups[1].Value } | Measure-Object -Maximum).Maximum
      $rows.Add("| $d | $s | $(if ($ok) { 'PASS' } else { 'FAIL' }) | $passed |")
      if (-not $ok) { $rows.Add(''); $rows.Add('```'); $sum = $lines | Where-Object { $_ -match 'Timed out|Expected|Actual|Which:|TestFailure|test description|\[E\]|Bad state|Exception' -and $_ -notmatch '^\d\d:\d\d \+\d+ -\d+: .*[^\]]$' } | ForEach-Object { $_.Trim() } | Select-Object -Unique
        $rows.Add(($sum -join "`n")); $rows.Add(''); $rows.Add((($lines | Select-Object -Last 15) -join "`n")); $rows.Add('```') }
    }
    # stop the device used here right away
    if ($d -eq 'android') { Invoke-Mac "$sdkEnv adb emu kill" | Out-Null } else { Invoke-Mac "xcrun simctl shutdown $target" | Out-Null }
  }
  & scp -o BatchMode=yes -q "${Mac}:$remote/pubspec.lock" (Join-Path $src 'pubspec.lock')
}
finally {
  Write-Host '== shutdown emulator + simulators'
  try { Invoke-Mac "$sdkEnv adb emu kill; pkill -f 'qemu-system' ; xcrun simctl shutdown all; pkill -x Simulator; pkill -x DeviceHub; pkill -x caffeinate; cd $remote/android 2>/dev/null && ./gradlew --stop >/dev/null 2>&1; adb kill-server; echo done" | Out-Null } catch { Write-Warning $_ }
  $body = @("# Mobile e2e run $date", '', "API: $ApiBaseUrl, account: $ClientEmail (no secrets in this file)", '',
            '| Device | Suite | Result | Last test counter |', '|---|---|---|---|') + $rows
  # One report per day: later runs of the same day append their table below the earlier ones.
  if (Test-Path $report) { Add-Content -Path $report -Value (@('', "## Run $(Get-Date -Format 'HH:mm')") + $body[2..($body.Count - 1)]) -Encoding utf8 } else { Set-Content -Path $report -Value $body -Encoding utf8 }
  Write-Host "Report: $report"
}
if ($failed) { exit 1 }
