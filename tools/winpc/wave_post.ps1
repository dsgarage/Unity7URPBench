# 後処理: 集計 -> グラフ -> 並べ画像 -> 動画。既存の venv(U7B\.venv)を使うだけで、何も導入しない。
param([Parameter(Mandatory = $true)][string]$RunId)

. "$PSScriptRoot\wave_common.ps1"

Set-Location (Join-Path $Root 'tools')
$rd = "..\results-wave\$RunId"

foreach ($m in 'aggregate', 'plot', 'sheet') {
    & $Py -m "wavemesh.$m" $rd
    if ($LASTEXITCODE -ne 0) { Write-Host "[WavePost] FAIL $m (exit=$LASTEXITCODE)"; exit 1 }
}
& $Py -m wavemesh.video $rd --ffmpeg $Ffmpeg
if ($LASTEXITCODE -ne 0) { Write-Host "[WavePost] FAIL video (exit=$LASTEXITCODE)"; exit 1 }
Write-Host "[WavePost] done run_id=$RunId"
