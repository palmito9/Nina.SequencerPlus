# usage: hx.ps1 <logfile or none> <harness args...>
$ErrorActionPreference = 'Continue'
$logTo = $args[0]
$rest = @()
if ($args.Count -gt 1) { $rest = $args[1..($args.Count - 1)] }
$dll = Join-Path $PSScriptRoot 'bin\Debug\net10.0-windows\SPTestHarness.dll'
if ($logTo -and $logTo -ne 'none') {
    & dotnet $dll @rest 2>&1 | ForEach-Object { "$_" } | Out-File -FilePath $logTo -Encoding utf8
    "exit=$LASTEXITCODE -> $logTo"
} else {
    & dotnet $dll @rest 2>&1 | ForEach-Object { "$_" }
    "exit=$LASTEXITCODE"
}
