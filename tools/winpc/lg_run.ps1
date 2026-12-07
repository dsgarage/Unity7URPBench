# LED パネルの GI の走行を始める: plan.json と env.json を作り、タスクスケジューラ経由で Session 1 の lg_session.ps1 を動かす。
# 戻りはすぐ。進み具合は lg_status.ps1 で見る。
# -Resume: 途中で止まった走行の続き。plan.json と env.json は作り直さず、タスクの起動だけ行う(終わった項目は lg_session 側で飛ばす)。
# -Cases: 計測するケース(カンマ区切り。$LgMeasureCases の中から)。-Quick のときの既定は set-merged,set-shadow-fog,arena-mask。
# -ExclusiveFullscreen: measure の項目だけ排他の全画面で起動する(窓のままで fps が表示の周期に張り付いたときの予備。capture は常に窓)。
param(
    [Parameter(Mandatory = $true)][string]$RunId,
    [switch]$Quick,
    [string]$Only = '',
    [string]$Cases = '',
    [switch]$Resume,
    [int]$Rounds = 2,
    [switch]$NoCapture,
    [switch]$ExclusiveFullscreen
)

. "$PSScriptRoot\lg_common.ps1"

$runDir = Join-Path $Root "results-ledgi\$RunId"
$utf8 = New-Object Text.UTF8Encoding $false

if ($Resume) {
    if (-not (Test-Path (Join-Path $runDir 'plan.json'))) { Write-Host "[LgRun] plan.json not found: $runDir"; exit 1 }
    $items = @((Get-Content (Join-Path $runDir 'plan.json') -Raw | ConvertFrom-Json) | ForEach-Object { $_ })
    $labels = @($items | ForEach-Object { $_.label } | Select-Object -Unique)
} else {
    New-Item -ItemType Directory -Force $runDir | Out-Null

    # 対象の構成(exe があるものだけ。-Only で絞る。-Only なしは 4 構成)
    $want = if ($Only) { $Only.Split(',') | ForEach-Object { $_.Trim() } } else { $null }
    $candidates = if ($want) { $want } else { @($LgBuilds | ForEach-Object { $_.Label }) }
    $labels = @()
    foreach ($l in $candidates) {
        [void](Get-LgBuildEntry -Label $l)
        if (-not (Test-Path (Get-LgExePath -Label $l))) { Write-Host "[LgRun] skip ${l}: exe not found"; continue }
        $labels += $l
    }
    if ($labels.Count -eq 0) { Write-Host '[LgRun] no builds to run'; exit 1 }

    # 計測するケース
    $measureCases = @($LgMeasureCases)
    $captureCases = @($LgCaptureCases)
    $warm = 5; $sec = 30; $timeoutMin = 4
    if ($Quick) {
        $Rounds = 1; $warm = 2; $sec = 8; $timeoutMin = 2
        $measureCases = @('set-merged', 'set-shadow-fog', 'arena-mask')
        $captureCases = @('set-shadow-fog')
    }
    if ($Cases) {
        $measureCases = @($Cases.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        foreach ($c in $measureCases) {
            if ($LgMeasureCases -notcontains $c) { Write-Host "[LgRun] unknown measure case: $c"; exit 1 }
        }
    }
    $fs = $(if ($ExclusiveFullscreen) { 1 } else { 0 })

    # plan 1(measure): 周 r ごとに label の順番を回し、各 label の中は r が偶数ならケースの表の順、奇数なら逆順。撮影(shot=1)は 1 周目だけ
    $items = @()
    for ($r = 0; $r -lt $Rounds; $r++) {
        for ($i = 0; $i -lt $labels.Count; $i++) {
            $label = $labels[($i + $r) % $labels.Count]
            $order = if ($r % 2 -eq 0) { $measureCases } else { @($measureCases[($measureCases.Count - 1)..0]) }
            foreach ($c in $order) {
                $items += [pscustomobject]@{
                    label = $label; case = $c; mode = 'measure'; run = ($r + 1)
                    shot = $(if ($r -eq 0) { 1 } else { 0 })
                    warm = $warm; sec = $sec; vsync = 0; fullscreen = $fs; timeout_min = $timeoutMin
                }
            }
        }
    }
    # plan 2(shot): 全 label x 撮影だけのケース。計測 0 秒
    foreach ($l in $labels) {
        foreach ($c in $LgShotOnlyCases) {
            $items += [pscustomobject]@{
                label = $l; case = $c; mode = 'shot'; run = 1
                shot = 1
                warm = 3; sec = 0; vsync = 0; fullscreen = 0; timeout_min = 2
            }
        }
    }
    # plan 3(capture): 並べた動画用の構成 x ケース。窓のまま(DDA が排他の全画面を撮れない可能性があるため)
    if (-not $NoCapture) {
        foreach ($l in $LgCaptureLabels) {
            if ($labels -notcontains $l) { continue }
            foreach ($c in $captureCases) {
                $items += [pscustomobject]@{
                    label = $l; case = $c; mode = 'capture'; run = 1
                    shot = 0
                    warm = $warm; sec = $sec; vsync = 0; fullscreen = 0; timeout_min = $timeoutMin
                }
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
    foreach ($l in $labels) { $exeTimes[$l] = (Get-Item (Get-LgExePath -Label $l)).LastWriteTime.ToString('s') }
    $urpVersions = @{}
    foreach ($v in $LgVersions) {
        $urpVersions[$v.Version] = try { Get-LgPackageVersion -Project (Get-LgProject -Version $v.Version) -Package 'com.unity.render-pipelines.universal' } catch { '' }
    }
    $head = (git -C $Root rev-parse HEAD)
    $envInfo = [ordered]@{
        run_id = $RunId; quick = [bool]$Quick; rounds = $Rounds; no_capture = [bool]$NoCapture; exclusive_fullscreen = [bool]$ExclusiveFullscreen
        capture_mode = $LgCaptureMode; capture_fps = $LgCaptureFps; git_head = "$head"
        upstream_commit = $LgUpstream.commit; urp_versions = $urpVersions; graphics_api = 'D3D11'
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
$tr = "powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File $Root\tools\winpc\lg_session.ps1 -RunId $RunId"
if ($tr.Length -gt 261) { Write-Host "[LgRun] /TR too long ($($tr.Length))"; exit 1 }
schtasks /Create /TN U7C_LedGi /TR $tr /SC ONCE /ST 23:59 /IT /F | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Host "[LgRun] schtasks /Create failed ($LASTEXITCODE)"; exit 1 }
schtasks /Run /TN U7C_LedGi | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Host "[LgRun] schtasks /Run failed ($LASTEXITCODE)"; exit 1 }
Write-Host "[LgRun] started run_id=$RunId items=$($items.Count) labels=$($labels -join ',') quick=$([bool]$Quick) resume=$([bool]$Resume) exclusive=$([bool]$ExclusiveFullscreen)"
