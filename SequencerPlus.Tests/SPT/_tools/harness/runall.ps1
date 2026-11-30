param(
    [Parameter(Mandatory = $true)][string]$Gen,
    [Parameter(Mandatory = $true)][string]$AppData,
    [string]$Suites = 'SPT-01,SPT-02,SPT-03,SPT-04,SPT-05,SPT-21,SPT-90',
    [int]$Timeout = 300
)
$ErrorActionPreference = 'Continue'
$dll = Join-Path $PSScriptRoot 'bin\Debug\net10.0-windows\SPTestHarness.dll'
$checker = Join-Path (Split-Path -Parent $PSScriptRoot) 'check_sptest_log.py'
$manifest = Join-Path $Gen 'sptest_manifest.json'
$summary = Join-Path $Gen 'harness-run-summary.txt'
"Harness runs for $Gen" | Out-File -FilePath $summary -Encoding utf8
foreach ($prefix in $Suites.Split(',')) {
    $file = Get-ChildItem -Path (Join-Path $Gen 'Sequences') -Filter "$prefix *.json" | Select-Object -First 1
    if (-not $file) { "NO FILE for $prefix" | Out-File -FilePath $summary -Append -Encoding utf8; continue }
    $out = Join-Path $Gen ("run-" + $prefix + ".txt")
    & dotnet $dll run --appdata $AppData --templates (Join-Path $Gen 'Templates') --file $file.FullName --timeout $Timeout 2>&1 | ForEach-Object { "$_" } | Out-File -FilePath $out -Encoding utf8
    $logLine = Select-String -Path $out -Pattern '^\[run\] harness NINA log: (.*)$' | Select-Object -Last 1
    $finished = Select-String -Path $out -Pattern '^\[run\] finished' | Select-Object -Last 1
    "==================== $prefix : $($file.Name)" | Out-File -FilePath $summary -Append -Encoding utf8
    if ($finished) { $finished.Line | Out-File -FilePath $summary -Append -Encoding utf8 } else { "RUN DID NOT FINISH (see $out)" | Out-File -FilePath $summary -Append -Encoding utf8 }
    Select-String -Path $out -Pattern '^\[harness' | ForEach-Object { $_.Line } | Out-File -FilePath $summary -Append -Encoding utf8
    if ($logLine) {
        $log = $logLine.Matches[0].Groups[1].Value.Trim()
        & python $checker $log --manifest $manifest *>> $summary
    }
}
"DONE" | Out-File -FilePath $summary -Append -Encoding utf8
