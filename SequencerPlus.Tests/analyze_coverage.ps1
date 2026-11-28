$reports = Get-ChildItem 'SequencerPlus.Tests\TestResults' -Recurse -Filter 'coverage.cobertura.xml' | Sort-Object LastWriteTime -Descending
$latest = $reports | Select-Object -First 1
Write-Host "Reading: $($latest.FullName)"
[xml]$x = Get-Content $latest.FullName

Write-Host ""
Write-Host "=== OVERALL COVERAGE ==="
$lineRate   = [double]$x.coverage.'line-rate'
$branchRate = [double]$x.coverage.'branch-rate'
Write-Host ("  Lines:    {0,7:P2}  ({1} / {2})" -f $lineRate,   $x.coverage.'lines-covered',     $x.coverage.'lines-valid')
Write-Host ("  Branches: {0,7:P2}  ({1} / {2})" -f $branchRate, $x.coverage.'branches-covered',  $x.coverage.'branches-valid')

Write-Host ""
Write-Host "=== COVERAGE BY CLASS (sorted by lowest coverage) ==="

$classes = @()
foreach ($pkg in $x.coverage.packages.package) {
    foreach ($cls in $pkg.classes.class) {
        $shortName = ($cls.name -split '\.')[-1]
        if ($shortName -match '<>|GeneratedCode') { continue }
        $classes += [PSCustomObject]@{
            Class      = $shortName
            LineRate   = [double]$cls.'line-rate'
            BranchRate = [double]$cls.'branch-rate'
            LinesCov   = ($cls.lines.line | Where-Object { [int]$_.hits -gt 0 }).Count
            LinesTotal = ($cls.lines.line).Count
        }
    }
}

$classes | Sort-Object LineRate | Format-Table `
    Class,
    @{n='Line%';   e={'{0,6:P0}' -f $_.LineRate}},
    @{n='Branch%'; e={'{0,6:P0}' -f $_.BranchRate}},
    @{n='Lines';   e={'{0}/{1}' -f $_.LinesCov, $_.LinesTotal}} `
    -AutoSize | Out-String -Width 200
