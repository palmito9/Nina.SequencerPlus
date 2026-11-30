param(
    [Parameter(Mandatory = $true)][string]$Manifest,
    [int]$Count = 7,
    [string]$Out = '',
    [Parameter(Mandatory = $true)][string]$AppData
)
$checker = Join-Path (Split-Path -Parent $PSScriptRoot) 'check_sptest_log.py'
$logs = Get-ChildItem (Join-Path $AppData 'Logs') -Filter '*.log' | Sort-Object LastWriteTime -Descending | Select-Object -First $Count | Sort-Object LastWriteTime
$lines = @()
foreach ($l in $logs) {
    $res = & python $checker $l.FullName --manifest $Manifest 2>&1 | ForEach-Object { "$_" }
    $lines += $res | Where-Object { $_ -notmatch '^=== .* : NOT RUN$' -and $_ -ne '' }
    $lines += '------------------------------------------------------------'
}
if ($Out -ne '') { $lines | Out-File -FilePath $Out -Encoding utf8 } else { $lines }
