$reports = Get-ChildItem 'SequencerPlus.Tests\TestResults' -Recurse -Filter 'coverage.cobertura.xml' | Sort-Object LastWriteTime -Descending
$latest = $reports | Select-Object -First 1
[xml]$x = Get-Content $latest.FullName

Write-Host ""
Write-Host "=== OVERALL ==="
Write-Host ("  Lines:    {0,7:P2}  ({1} / {2})" -f [double]$x.coverage.'line-rate',   $x.coverage.'lines-covered',     $x.coverage.'lines-valid')
Write-Host ("  Branches: {0,7:P2}  ({1} / {2})" -f [double]$x.coverage.'branch-rate', $x.coverage.'branches-covered',  $x.coverage.'branches-valid')

$classes = @()
foreach ($pkg in $x.coverage.packages.package) {
    foreach ($cls in $pkg.classes.class) {
        $shortName = ($cls.name -split '\.')[-1]
        if ($shortName -match '<>|GeneratedCode|\bd__|_TypeMap|Symbol/') { continue }
        $allLines = $cls.lines.line
        if ($allLines -eq $null) { continue }
        $total = @($allLines).Count
        if ($total -eq 0) { continue }
        $covered = @($allLines | Where-Object { [int]$_.hits -gt 0 }).Count
        $classes += [PSCustomObject]@{
            Class      = $shortName
            LineRate   = [double]$cls.'line-rate'
            BranchRate = [double]$cls.'branch-rate'
            LinesCov   = $covered
            LinesTotal = $total
            Missed     = $total - $covered
        }
    }
}

Write-Host ""
Write-Host "=== TOP 25 PARTIALLY-COVERED CLASSES (1%-99% line cov, sorted by missed lines) ==="
$classes | Where-Object { $_.LineRate -gt 0.001 -and $_.LineRate -lt 0.99 } | Sort-Object Missed -Descending | Select-Object -First 25 | Format-Table `
    Class,
    @{n='Line%';   e={'{0,5:P0}' -f $_.LineRate}},
    @{n='Branch%'; e={'{0,5:P0}' -f $_.BranchRate}},
    @{n='Covered'; e={'{0}/{1}' -f $_.LinesCov, $_.LinesTotal}},
    @{n='Missed';  e={$_.Missed}} `
    -AutoSize | Out-String -Width 200

Write-Host "=== FULLY-COVERED CLASSES (line >= 99%) ==="
$classes | Where-Object { $_.LineRate -ge 0.99 } | Sort-Object Class | Format-Table `
    Class,
    @{n='Line%';   e={'{0,5:P0}' -f $_.LineRate}},
    @{n='Lines';   e={'{0}/{1}' -f $_.LinesCov, $_.LinesTotal}} `
    -AutoSize | Out-String -Width 200
