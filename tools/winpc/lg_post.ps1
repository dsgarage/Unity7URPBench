# 後処理: 集計 -> グラフ -> 見た目の比較 -> 動画 -> checks だけ書き直し。既存の venv(U7B\.venv)を使うだけで、何も導入しない。
# 最後の aggregate --checks-only は imgdiff の結果を checks の WARN に使うため、imgdiff のあとに置く(順を変えない)。
param([Parameter(Mandatory = $true)][string]$RunId)

. "$PSScriptRoot\lg_common.ps1"

Set-Location (Join-Path $Root 'tools')
$rd = "..\results-ledgi\$RunId"

foreach ($m in 'aggregate', 'plot', 'imgdiff') {
    & $Py -m "ledgi.$m" $rd
    if ($LASTEXITCODE -ne 0) { Write-Host "[LgPost] FAIL $m (exit=$LASTEXITCODE)"; exit 1 }
}
& $Py -m ledgi.video $rd --ffmpeg $Ffmpeg
if ($LASTEXITCODE -ne 0) { Write-Host "[LgPost] FAIL video (exit=$LASTEXITCODE)"; exit 1 }
& $Py -m ledgi.aggregate $rd --checks-only
if ($LASTEXITCODE -ne 0) { Write-Host "[LgPost] FAIL aggregate --checks-only (exit=$LASTEXITCODE)"; exit 1 }
Write-Host "[LgPost] done run_id=$RunId"
