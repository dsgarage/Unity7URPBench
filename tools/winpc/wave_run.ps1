# 波打つ Mesh の走行を始める: plan.json と env.json を作り、タスクスケジューラ経由で Session 1 の wave_session.ps1 を動かす。
# 戻りはすぐ。進み具合は wave_status.ps1 で見る。
# -Resume: 途中で止まった走行の続き。plan.json と env.json は作り直さず、タスクの起動だけ行う(終わった項目は wave_session 側で飛ばす)。
param(
    [Parameter(Mandatory = $true)][string]$RunId,
    [switch]$Quick,
    [string]$Only = '',
    [switch]$Resume,
    [int]$Rounds = 3,
    [int]$Vsync = 1,
    [int]$ResidentMb = 0,
    [switch]$NoCapture
)

. "$PSScriptRoot\wave_common.ps1"

$runDir = Join-Path $Root "results-wave\$RunId"
$utf8 = New-Object Text.UTF8Encoding $false

if ($Resume) {
    if (-not (Test-Path (Join-Path $runDir 'plan.json'))) { Write-Host "[WaveRun] plan.json not found: $runDir"; exit 1 }
    $items = @((Get-Content (Join-Path $runDir 'plan.json') -Raw | ConvertFrom-Json) | ForEach-Object { $_ })
    $labels = @($items | ForEach-Object { $_.label } | Select-Object -Unique)
} else {
    New-Item -ItemType Directory -Force $runDir | Out-Null

    # 対象の構成(exe があるものだけ。-Only で絞る。-Only なしは既定の 4 本)
    $want = if ($Only) { $Only.Split(',') | ForEach-Object { $_.Trim() } } else { $null }
    $candidates = if ($want) { $want } else { $WaveDefaultLabels }
    $labels = @()
    foreach ($l in $candidates) {
        [void](Get-WaveBuildEntry -Label $l)
        if (-not (Test-Path (Get-WaveExePath -Label $l))) { Write-Host "[WaveRun] skip ${l}: exe not found"; continue }
        $labels += $l
    }
    if ($labels.Count -eq 0) { Write-Host '[WaveRun] no builds to run'; exit 1 }

    # plan: 周 r ごとに label の順番を回し、各 label の中は r が偶数なら legacy -> improved9、奇数なら逆順。撮影は最後に label ごとに legacy -> improved9
    $warm = 5; $sec = 60; $timeoutMin = 4
    if ($Quick) { $Rounds = 1; $warm = 3; $sec = 15; $timeoutMin = 2 }
    $items = @()
    for ($r = 0; $r -lt $Rounds; $r++) {
        for ($i = 0; $i -lt $labels.Count; $i++) {
            $label = $labels[($i + $r) % $labels.Count]
            $order = if ($r % 2 -eq 0) { $WaveVariants } else { @($WaveVariants[($WaveVariants.Count - 1)..0]) }
            foreach ($v in $order) {
                $items += [pscustomobject]@{
                    label = $label; variant = $v; mode = 'measure'; run = ($r + 1)
                    shot = $(if ($r -eq 0) { 1 } else { 0 })
                    warm = $warm; sec = $sec; vsync = $Vsync; resident_mb = $ResidentMb; timeout_min = $timeoutMin
                }
            }
        }
    }
    foreach ($l in $(if ($NoCapture) { @() } else { $labels })) {
        foreach ($v in $WaveVariants) {
            $items += [pscustomobject]@{
                label = $l; variant = $v; mode = 'capture'; run = 1
                shot = 0
                warm = $warm; sec = $sec; vsync = $Vsync; resident_mb = $ResidentMb; timeout_min = $timeoutMin
            }
        }
    }
    $planJson = ConvertTo-Json -InputObject @($items) -Depth 4
    [IO.File]::WriteAllText((Join-Path $runDir 'plan.json'), $planJson, $utf8)

    # env.json(再現のための環境の記録。ユーザーのパスは入れない)
    $gpu = Get-CimInstance Win32_VideoController | Select-Object -First 1
    $os = Get-CimInstance Win32_OperatingSystem
    $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
    $exeTimes = @{}
    foreach ($l in $labels) { $exeTimes[$l] = (Get-Item (Get-WaveExePath -Label $l)).LastWriteTime.ToString('s') }
    $head = (git -C $Root rev-parse HEAD)
    $envInfo = [ordered]@{
        run_id = $RunId; quick = [bool]$Quick; resident_mb = $ResidentMb; no_capture = [bool]$NoCapture; capture_mode = $WaveCaptureMode; capture_fps = $WaveCaptureFps; git_head = "$head"
        cpu = $cpu.Name; gpu = $gpu.Name; gpu_driver = $gpu.DriverVersion
        resolution = "$($gpu.CurrentHorizontalResolution)x$($gpu.CurrentVerticalResolution)@$($gpu.CurrentRefreshRate)"
        os = "$($os.Caption) $($os.Version)"
        power_scheme = ((powercfg /getactivescheme) -join ' ')
        exe_times = $exeTimes
    }
    [IO.File]::WriteAllText((Join-Path $runDir 'env.json'), (ConvertTo-Json -InputObject $envInfo -Depth 4), $utf8)
}

Stop-CsSessionZeroLicensing

# Session 1(ユーザーのデスクトップ)で動かす。/TR は 261 文字以内
$tr = "powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File $Root\tools\winpc\wave_session.ps1 -RunId $RunId"
if ($tr.Length -gt 261) { Write-Host "[WaveRun] /TR too long ($($tr.Length))"; exit 1 }
schtasks /Create /TN U7C_Wave /TR $tr /SC ONCE /ST 23:59 /IT /F | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Host "[WaveRun] schtasks /Create failed ($LASTEXITCODE)"; exit 1 }
schtasks /Run /TN U7C_Wave | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Host "[WaveRun] schtasks /Run failed ($LASTEXITCODE)"; exit 1 }
Write-Host "[WaveRun] started run_id=$RunId items=$($items.Count) labels=$($labels -join ',') quick=$([bool]$Quick) resume=$([bool]$Resume) vsync=$Vsync"
