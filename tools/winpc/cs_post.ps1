# 後処理: 集計 -> 差の開始 -> グラフ -> 並べ画像 -> 比較動画。既存の venv(U7B\.venv)を使うだけで、何も導入しない。
param([Parameter(Mandatory = $true)][string]$RunId)

. "$PSScriptRoot\cs_common.ps1"

Set-Location (Join-Path $Root 'tools')
$rd = "..\results-cs\$RunId"

foreach ($m in 'aggregate', 'diffstart', 'plot', 'sheet') {
    & $Py -m "csbench.$m" $rd
    if ($LASTEXITCODE -ne 0) { Write-Host "[CsPost] FAIL $m (exit=$LASTEXITCODE)"; exit 1 }
}
& $Py -m csbench.video $rd --ffmpeg $Ffmpeg
if ($LASTEXITCODE -ne 0) { Write-Host "[CsPost] FAIL video (exit=$LASTEXITCODE)"; exit 1 }
Write-Host "[CsPost] done run_id=$RunId"
