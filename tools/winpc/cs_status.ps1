# 走行の進み具合: progress.log の最後の 20 行と ALL_DONE の有無
param([Parameter(Mandatory = $true)][string]$RunId)

. "$PSScriptRoot\cs_common.ps1"

$runDir = Join-Path $Root "results-cs\$RunId"
$progress = Join-Path $runDir 'progress.log'
if (Test-Path $progress) {
    Get-Content $progress -Tail 20
} else {
    Write-Host '[CsStatus] progress.log not found'
}
$done = Test-Path (Join-Path $runDir 'ALL_DONE')
Write-Host "[CsStatus] ALL_DONE=$done"
