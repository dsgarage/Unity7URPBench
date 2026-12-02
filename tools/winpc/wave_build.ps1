# 波打つ Mesh のプレイヤーをビルドする(ssh のバッチモード)。-Label all は既定の 4 本を順に。個別には 6 つのどれでも指定できる。
# Start-Process -Wait は使わない: Unity が事前起動する VBCSCompiler / dotnet の子プロセスまで待って戻らないため。
param([string]$Label = 'all')

. "$PSScriptRoot\wave_common.ps1"

$entries = if ($Label -eq 'all') { @($WaveDefaultLabels | ForEach-Object { Get-WaveBuildEntry -Label $_ }) } else { @(Get-WaveBuildEntry -Label $Label) }
New-Item -ItemType Directory -Force (Join-Path $Root 'logs') | Out-Null
New-Item -ItemType Directory -Force (Join-Path $Root 'Builds') | Out-Null

$failed = 0
foreach ($e in $entries) {
    $proj = Join-Path $Root $e.Project
    $exe = Get-WaveExePath -Label $e.Label
    $log = Join-Path $Root "logs\wave_build_$($e.Label).log"

    if ($e.Backend -eq 'IL2CPP') {
        $variation = Join-Path (Split-Path $e.Editor) 'Data\PlaybackEngines\windowsstandalonesupport\Variations\win64_player_nondevelopment_il2cpp'
        if (-not (Test-Path $variation)) {
            Write-Host "[WaveBuild] label=$($e.Label) result=SKIP (IL2CPP module missing)"
            continue
        }
    }

    # 空の Assets を先に作る(既知の罠: 無いと Unity がプロジェクトとして開かない)
    New-Item -ItemType Directory -Force (Join-Path $proj 'Assets') | Out-Null

    $unityArgs = @(
        '-batchmode', '-nographics', '-quit',
        '-projectPath', $proj,
        '-buildTarget', 'Win64',
        '-executeMethod', $WaveBuildMethod,
        '-csLabel', $e.Label,
        '-csBackend', $e.Backend,
        '-csOut', (Split-Path $exe -Parent)
    )
    if ($e.GcIncremental -ne '') { $unityArgs += @('-csGcIncremental', $e.GcIncremental) }
    $unityArgs += @('-logFile', $log)

    $t0 = Get-Date
    Write-Host "[WaveBuild] label=$($e.Label) start backend=$($e.Backend) gcIncremental=$($e.GcIncremental)"
    $p = Start-Process -FilePath $e.Editor -ArgumentList $unityArgs -PassThru -NoNewWindow
    $null = $p.Handle   # ExitCode を取れるようにハンドルを保持する
    if (-not $p.WaitForExit(3600000)) { $p.Kill(); $p.WaitForExit() }
    $code = $p.ExitCode
    $sec = [int]((Get-Date) - $t0).TotalSeconds

    Stop-CsBuildLeftovers -Since $t0 -EditorExe $e.Editor

    # 差分ビルドでは exe 自体が書き換わらないことがあるので、ビルド先のどれかのファイルが更新されたかで見る
    $built = (Test-Path $exe) -and [bool](Get-ChildItem (Split-Path $exe -Parent) -Recurse -File | Where-Object { $_.LastWriteTime -ge $t0 } | Select-Object -First 1)
    if ($code -eq 0 -and $built) {
        Write-Host "[WaveBuild] label=$($e.Label) result=OK exit=$code sec=$sec"
    } else {
        $failed++
        Write-Host "[WaveBuild] label=$($e.Label) result=FAIL exit=$code exe=$built sec=$sec log=$log"
        if (Test-Path $log) {
            Select-String -Path $log -Pattern 'error' -SimpleMatch | Select-Object -First 30 | ForEach-Object { Write-Host $_.Line }
        }
    }
}
if ($failed -gt 0) { exit 1 }
