$d = Join-Path $env:LOCALAPPDATA 'dsr\staging\logs'
Get-ChildItem $d | Sort-Object LastWriteTime -Descending | Select-Object -First 8 | ForEach-Object { "$($_.Name) $($_.LastWriteTime) $($_.Length)" }
foreach ($f in (Get-ChildItem $d -Filter 'api*' | Sort-Object LastWriteTime -Descending | Select-Object -First 3)) {
  "--- $($f.Name)"
  Select-String -Path $f.FullName -Pattern 'sms|msegat|sender' -CaseSensitive:$false | Select-Object -Last 6 | ForEach-Object { $_.Line.Substring(0, [Math]::Min(200, $_.Line.Length)) }
}
