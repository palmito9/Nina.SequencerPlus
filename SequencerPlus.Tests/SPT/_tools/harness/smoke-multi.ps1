param(
    [string]$Names = 'SPT-01,SPT-02,SPT-03',
    [Parameter(Mandatory = $true)][string]$OutDir,
    [Parameter(Mandatory = $true)][string]$NinaExe,
    [Parameter(Mandatory = $true)][string]$ProfileId,
    [string]$SuiteDir = ''
)
if (-not $SuiteDir) { $SuiteDir = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
foreach ($n in $Names.Split(',')) {
    $f = Get-ChildItem -LiteralPath $SuiteDir -Filter "$n *.json" | Select-Object -First 1
    if (-not $f) { "no file for $n"; continue }
    & powershell -NoProfile -File (Join-Path $PSScriptRoot 'smoke.ps1') -Sequence $f.FullName -Out (Join-Path $OutDir "smoke-$n.txt") -NinaExe $NinaExe -ProfileId $ProfileId -SettleSec 30
    "done $n exit=$LASTEXITCODE"
    Start-Sleep -Seconds 5
}
