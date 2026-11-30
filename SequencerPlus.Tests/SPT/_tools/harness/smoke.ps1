param(
    [Parameter(Mandatory = $true)][string]$Sequence,
    [Parameter(Mandatory = $true)][string]$Out,
    [Parameter(Mandatory = $true)][string]$NinaExe,
    [Parameter(Mandatory = $true)][string]$ProfileId,
    [int]$SettleSec = 30,
    [int]$MaxWaitSec = 180
)
$logDir = Join-Path $env:LOCALAPPDATA 'NINA\Logs'
$report = New-Object System.Collections.Generic.List[string]
if (@(Get-Process -Name NINA -ErrorAction SilentlyContinue).Count -gt 0) {
    "SKIPPED: NINA is already running" | Out-File -FilePath $Out -Encoding utf8
    exit 3
}
if (-not (Test-Path -LiteralPath $Sequence)) { "SKIPPED: sequence not found $Sequence" | Out-File -FilePath $Out -Encoding utf8; exit 2 }
$argLine = '-p ' + $ProfileId + ' -s "' + $Sequence + '"'
$start = Get-Date
$p = Start-Process -FilePath $NinaExe -ArgumentList $argLine -PassThru
$report.Add("Started NINA pid=$($p.Id) at $($start.ToString('s')) args: $argLine")
$log = $null
$loadedAt = $null
$abort = $null
while (((Get-Date) - $start).TotalSeconds -lt $MaxWaitSec) {
    Start-Sleep -Seconds 2
    if ($p.HasExited) { $abort = "NINA exited by itself (code $($p.ExitCode))"; break }
    if (-not $log) {
        $log = Get-ChildItem -Path $logDir -Filter "*.$($p.Id)-*.log" -ErrorAction SilentlyContinue | Select-Object -First 1
        continue
    }
    $text = $null
    try {
        $fs = [System.IO.File]::Open($log.FullName, 'Open', 'Read', 'ReadWrite')
        $sr = New-Object System.IO.StreamReader($fs)
        $text = $sr.ReadToEnd()
        $sr.Close(); $fs.Close()
    } catch { continue }
    if ($text -match 'Successfully connected') { $abort = 'EQUIPMENT CONNECTED - aborting immediately'; break }
    if (-not $loadedAt -and ($text -match 'Loading sequence file' -or $text -match 'Auto load sequence file not found')) { $loadedAt = Get-Date }
    if ($loadedAt -and ((Get-Date) - $loadedAt).TotalSeconds -ge $SettleSec) { break }
}
if (-not $p.HasExited) {
    Stop-Process -Id $p.Id -Force
    $report.Add("Stopped pid=$($p.Id) after $([int]((Get-Date) - $start).TotalSeconds) s")
}
if ($abort) { $report.Add("ABORT: $abort") }
if (-not $loadedAt) { $report.Add('WARNING: no "Loading sequence file" line seen') }
if ($log) {
    $report.Add("Log: $($log.FullName)")
    Start-Sleep -Seconds 1
    $lines = Get-Content -LiteralPath $log.FullName
    $keep = $lines | Select-String -Pattern '\|(ERROR|WARNING)\||Loading sequence file|sequence file not found|Deserialize failed|unknown sequence item|Unknown instruction|Invalid template JSON|Successfully connected|Successfully loaded plugin Sequencer|Sequencer\+|SequencerPlus|NOT AVAILABLE|Exception' | ForEach-Object { $_.Line }
    $report.Add("Matched lines: $(@($keep).Count) of $($lines.Count)")
    foreach ($k in $keep) { $report.Add($k) }
}
$report | Out-File -FilePath $Out -Encoding utf8
