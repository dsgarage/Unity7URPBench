# LED パネルの GI のプレイヤーをビルドする(ssh のバッチモード)。-Label all は 4 構成を順に。
# 先に Sync-LgBenchFiles で計測用の C# を差し込む。ビルドのあと logscan で results-ledgi\upgrade\build_<label>_issues.txt を出す。
# Start-Process -Wait は使わない: Unity が事前起動する VBCSCompiler / dotnet の子プロセスまで待って戻らないため(Invoke-LgUnity が代わりをする)。
param([string]$Label = 'all')

. "$PSScriptRoot\lg_common.ps1"

$entries = if ($Label -eq 'all') { @($LgBuilds) } else { @(Get-LgBuildEntry -Label $Label) }
New-Item -ItemType Directory -Force (Join-Path $Root 'logs') | Out-Null
New-Item -ItemType Directory -Force (Join-Path $Root 'Builds') | Out-Null
New-Item -ItemType Directory -Force (Join-Path $Root 'results-ledgi\upgrade') | Out-Null

$failed = 0
foreach ($e in $entries) {
    $proj = Get-LgProject -Version $e.Version
    $exe = Get-LgExePath -Label $e.Label
    $log = Join-Path $Root "logs\lg_build_$($e.Label).log"
    $issues = Join-Path $Root "results-ledgi\upgrade\build_$($e.Label)_issues.txt"

    if ($e.Backend -eq 'IL2CPP') {
        $variation = Join-Path (Split-Path $e.Editor) 'Data\PlaybackEngines\windowsstandalonesupport\Variations\win64_player_nondevelopment_il2cpp'
        if (-not (Test-Path $variation)) {
            Write-Host "[LgBuild] label=$($e.Label) result=SKIP (IL2CPP module missing)"
            continue
        }
    }

    if (-not (Test-Path (Join-Path $proj 'Assets'))) {
        $failed++
        Write-Host "[LgBuild] label=$($e.Label) result=FAIL project not found: $proj (run lg_prepare.ps1 first)"
        continue
    }
    Sync-LgBenchFiles -Project $proj

    $unityArgs = @(
        '-batchmode', '-nographics', '-quit',
        '-projectPath', $proj,
        '-buildTarget', 'Win64',
        '-executeMethod', $LgBuildMethod,
        '-lgLabel', $e.Label,
        '-lgBackend', $e.Backend,
        '-lgOut', (Split-Path $exe -Parent),
        '-lgUpstream', $LgUpstream.commit,
        '-logFile', $log
    )

    $t0 = Get-Date
    Write-Host "[LgBuild] label=$($e.Label) start backend=$($e.Backend)"
    $code = Invoke-LgUnity -Editor $e.Editor -UnityArgs $unityArgs
    $sec = [int]((Get-Date) - $t0).TotalSeconds

    $rc = Invoke-LgLogScan -Log $log -Out $issues -Kind 'build'
    if ($rc -ne 0) { Write-Host "[LgBuild] label=$($e.Label) logscan exit=$rc" }

    # 差分ビルドでは exe 自体が書き換わらないことがあるので、ビルド先のどれかのファイルが更新されたかで見る
    $built = (Test-Path $exe) -and [bool](Get-ChildItem (Split-Path $exe -Parent) -Recurse -File | Where-Object { $_.LastWriteTime -ge $t0 } | Select-Object -First 1)
    $okLog = (Test-Path $log) -and [bool](Select-String -Path $log -Pattern '[LgBuild] result=Succeeded' -SimpleMatch | Select-Object -First 1)
    if ($code -eq 0 -and $built -and $okLog) {
        Write-Host "[LgBuild] label=$($e.Label) result=OK exit=$code sec=$sec"
    } else {
        $failed++
        Write-Host "[LgBuild] label=$($e.Label) result=FAIL exit=$code exe=$built succeeded_log=$okLog sec=$sec log=$log"
        if (Test-Path $log) {
            Select-String -Path $log -Pattern 'error' -SimpleMatch | Select-Object -First 30 | ForEach-Object { Write-Host $_.Line }
        }
    }
}
if ($failed -gt 0) { exit 1 }
