$src = Get-Content "$PSScriptRoot\uat-seed.ps1" -Raw
$cut = $src.IndexOf('# ---- clean data')
Invoke-Expression $src.Substring(0, $cut)
$w = Invoke-Api GET '/api/v1/admin/catalog/services?active=true&pageSize=200' $adm $null
$w.Status; $w.Text.Substring(0, [Math]::Min(600, $w.Text.Length))
