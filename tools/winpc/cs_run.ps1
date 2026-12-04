# 計測の走行を始める: plan.json と env.json を作り、タスクスケジューラ経由で Session 1 の cs_session.ps1 を動かす。
# 戻りはすぐ。進み具合は cs_status.ps1 で見る。
param(
    [Parameter(Mandatory = $true)][string]$RunId,
    [switch]$Quick,
    [string]$Only = ''
)

. "$PSScriptRoot\cs_common.ps1"

$runDir = Join-Path $Root "results-cs\$RunId"
New-Item -ItemType Directory -Force $runDir | Out-Null
$utf8 = New-Object Text.UTF8Encoding $false

# 対象の構成(exe があるものだけ。-Only で絞る)
$want = if ($Only) { $Only.Split(',') | ForEach-Object { $_.Trim() } } else { $null }
$labels = @()
foreach ($b in $CsBuilds) {
    if ($want -and ($want -notcontains $b.Label)) { continue }
    if (-not (Test-Path (Get-CsExePath -Label $b.Label))) { Write-Host "[CsRun] skip $($b.Label): exe not found"; continue }
    $labels += $b.Label
}
if ($labels.Count -eq 0) { Write-Host '[CsRun] no builds to run'; exit 1 }

# plan: 計測は周ごとに順番を回す(1 周目 A B C D、2 周目 B C D A、3 周目 C D A B)。撮影は最後に A B C D
$rounds = if ($Quick) { 1 } else { 3 }
$timeoutMin = if ($Quick) { 10 } else { 40 }
$timecap = if ($Quick) { 0.5 } else { 2.0 }
$sizes = if ($Quick) { '100,10000' } else { '' }
$items = @()
for ($r = 0; $r -lt $rounds; $r++) {
    for ($i = 0; $i -lt $labels.Count; $i++) {
        $items += [pscustomobject]@{
            label = $labels[($i + $r) % $labels.Count]; mode = 'measure'; run = ($r + 1)
            screenshots = $(if ($r -eq 0) { 1 } else { 0 }); present_sec = 3
            timecap = $timecap; sizes = $sizes; timeout_min = $timeoutMin
        }
    }
}
foreach ($l in $labels) {
    $items += [pscustomobject]@{
        label = $l; mode = 'capture'; run = 1
        screenshots = 1; present_sec = $(if ($Quick) { 3 } else { 8 })
        timecap = $timecap; sizes = $sizes; timeout_min = $timeoutMin
    }
}
$planJson = ConvertTo-Json -InputObject @($items) -Depth 4
[IO.File]::WriteAllText((Join-Path $runDir 'plan.json'), $planJson, $utf8)

# env.json(再現のための環境の記録。ユーザーのパスは入れない)
$gpu = Get-CimInstance Win32_VideoController | Select-Object -First 1
$os = Get-CimInstance Win32_OperatingSystem
$cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
$exeTimes = @{}
foreach ($l in $labels) { $exeTimes[$l] = (Get-Item (Get-CsExePath -Label $l)).LastWriteTime.ToString('s') }
$head = (git -C $Root rev-parse HEAD)
$envInfo = [ordered]@{
    run_id = $RunId; quick = [bool]$Quick; capture_mode = $CaptureMode; git_head = "$head"
    cpu = $cpu.Name; gpu = $gpu.Name; gpu_driver = $gpu.DriverVersion
    resolution = "$($gpu.CurrentHorizontalResolution)x$($gpu.CurrentVerticalResolution)@$($gpu.CurrentRefreshRate)"
    os = "$($os.Caption) $($os.Version)"
    power_scheme = ((powercfg /getactivescheme) -join ' ')
    exe_times = $exeTimes
}
[IO.File]::WriteAllText((Join-Path $runDir 'env.json'), (ConvertTo-Json -InputObject $envInfo -Depth 4), $utf8)

Stop-CsSessionZeroLicensing

# Session 1(ユーザーのデスクトップ)で動かす。/TR は 261 文字以内
$tr = "powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File $Root\tools\winpc\cs_session.ps1 -RunId $RunId"
if ($tr.Length -gt 261) { Write-Host "[CsRun] /TR too long ($($tr.Length))"; exit 1 }
schtasks /Create /TN U7C_CsBench /TR $tr /SC ONCE /ST 23:59 /IT /F | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Host "[CsRun] schtasks /Create failed ($LASTEXITCODE)"; exit 1 }
schtasks /Run /TN U7C_CsBench | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Host "[CsRun] schtasks /Run failed ($LASTEXITCODE)"; exit 1 }
Write-Host "[CsRun] started run_id=$RunId items=$($items.Count) labels=$($labels -join ',') quick=$([bool]$Quick)"
