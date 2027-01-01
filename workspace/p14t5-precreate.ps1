# p14 t5: pre-register fake staging phones (otp/request + otp/verify with consent). Staging must be on the DEV SMS sender.
param([string[]]$Phones)
$base = 'http://localhost:5300'
$key = (Get-Content (Join-Path $env:LOCALAPPDATA 'dsr\secrets\test-support-key.txt') -Raw).Trim()
foreach ($phone in $Phones) {
  if ($phone -notmatch '^\+96650000(01[5-9]\d)$') { "refused: $phone"; continue }
  $r1 = Invoke-WebRequest -Method Post -Uri "$base/api/v1/auth/otp/request" -ContentType 'application/json' -Body (@{ mobile = $phone; language = 'EN' } | ConvertTo-Json) -SkipHttpErrorCheck
  $code = $null
  for ($i = 0; $i -lt 15 -and -not $code; $i++) {
    Start-Sleep 1
    $o = Invoke-WebRequest -Uri "$base/api/test-support/outbox/latest?to=$([uri]::EscapeDataString($phone))&kind=otp" -Headers @{ 'X-Test-Support-Key' = $key } -SkipHttpErrorCheck
    if ($o.StatusCode -eq 200) { $code = ($o.Content | ConvertFrom-Json).code }
  }
  if (-not $code) { "$phone request $($r1.StatusCode) no code"; continue }
  $body = @{ mobile = $phone; code = $code; clientType = 'mobile'; fullName = "QA p14 $($phone.Substring($phone.Length-3))"; preferredLanguage = 'EN'
    acceptTerms = $true; acceptPrivacy = $true; termsVersion = '1.0'; privacyVersion = '1.0'; marketingOptIn = $false } | ConvertTo-Json
  $r2 = Invoke-WebRequest -Method Post -Uri "$base/api/v1/auth/otp/verify" -ContentType 'application/json' -Body $body -SkipHttpErrorCheck
  "$phone request $($r1.StatusCode) verify $($r2.StatusCode)"
}
