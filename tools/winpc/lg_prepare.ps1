# 元リポジトリ(Yothuba3/unity-led-gi)の作業コピーを用意し、版ごとのアップグレードのエラーと警告を記録する。
# 各版で 2 回開く: step1 = 元リポジトリだけ、step2 = 計測用の C# を差し込んだあと。
# -Fresh: 既存の作業コピーを <proj>_old_<日時> に改名してから clone し直す(削除はしない)。
# -ManifestFix: URP の版をエディタ同梱に合わせ、com.unity.pipeline を manifest から外す(step1 が失敗したときだけ、メインの指示で使う)。
# -AcceptApiUpdate: Unity に -accept-apiupdate を渡す(元のスクリプトを自動で書き換える。同上)。
param(
    [string]$Version = 'all',
    [switch]$Fresh,
    [switch]$ManifestFix,
    [switch]$AcceptApiUpdate
)

. "$PSScriptRoot\lg_common.ps1"

New-Item -ItemType Directory -Force (Join-Path $Root 'logs') | Out-Null
New-Item -ItemType Directory -Force $LgProjRoot | Out-Null

function Invoke-LgManifestFix {
    param([Parameter(Mandatory = $true)][string]$Project, [Parameter(Mandatory = $true)][string]$EditorExe)
    $manifest = Join-Path $Project 'Packages\manifest.json'
    $builtin = Join-Path (Split-Path $EditorExe) 'Data\Resources\PackageManager\BuiltInPackages\com.unity.render-pipelines.universal\package.json'
    if (-not (Test-Path $builtin)) { throw "builtin URP package.json not found: $builtin" }
    $urpVer = (Get-Content $builtin -Raw | ConvertFrom-Json).version
    $text = [IO.File]::ReadAllText($manifest)
    $text = [regex]::Replace($text, '("com\.unity\.render-pipelines\.universal"\s*:\s*")[^"]*(")', ('${1}' + $urpVer + '${2}'))
    $text = [regex]::Replace($text, '(?m)^[ \t]*"com\.unity\.pipeline"\s*:\s*"[^"]*",?[ \t]*\r?\n', '')
    $text = [regex]::Replace($text, ',(\s*\})', '${1}')
    [IO.File]::WriteAllText($manifest, $text, (New-Object Text.UTF8Encoding $false))
    Write-Host "[LgPrepare] manifest fixed: urp=$urpVer, com.unity.pipeline removed"
}

function Invoke-LgPrepareVersion {
    param([Parameter(Mandatory = $true)]$Entry)
    $ver = $Entry.Version
    $proj = Get-LgProject -Version $ver
    $upDir = Join-Path $Root "results-ledgi\upgrade\$ver"
    New-Item -ItemType Directory -Force $upDir | Out-Null
    $commit = $LgUpstream.commit
    $unityExtra = @()
    if ($AcceptApiUpdate) { $unityExtra += '-accept-apiupdate' }
    $switches = @()
    if ($Fresh) { $switches += '-Fresh' }
    if ($ManifestFix) { $switches += '-ManifestFix' }
    if ($AcceptApiUpdate) { $switches += '-AcceptApiUpdate' }

    # 1. clone(-Fresh のときは既存を改名してから)
    if ($Fresh -and (Test-Path $proj)) {
        $stamp = Get-Date -Format 'yyyyMMddHHmmss'
        Rename-Item -Path $proj -NewName ((Split-Path $proj -Leaf) + "_old_$stamp")
        Write-Host "[LgPrepare] $ver renamed old copy (stamp=$stamp)"
    }
    if (-not (Test-Path (Join-Path $proj '.git'))) {
        & $Git clone $LgUpstream.url $proj
        if ($LASTEXITCODE -ne 0) { Write-Host "[LgPrepare] $ver FAIL clone (exit=$LASTEXITCODE)"; return $false }
    }
    & $Git -C $proj fetch origin
    if ($LASTEXITCODE -ne 0) { Write-Host "[LgPrepare] $ver FAIL fetch (exit=$LASTEXITCODE)"; return $false }
    & $Git -C $proj checkout -f --detach $commit
    if ($LASTEXITCODE -ne 0) { Write-Host "[LgPrepare] $ver FAIL checkout (exit=$LASTEXITCODE)"; return $false }
    $head = (& $Git -C $proj rev-parse HEAD)
    if ("$head".Trim() -ne $commit) { Write-Host "[LgPrepare] $ver FAIL commit mismatch head=$head want=$commit"; return $false }
    Write-Host "[LgPrepare] $ver clone OK commit=$commit"

    if ($ManifestFix) { Invoke-LgManifestFix -Project $proj -EditorExe $Entry.Editor }

    # 2. step1: 元リポジトリだけで開く(Library が無いときだけ)
    $step1Exit = 'skipped'
    $log1 = Join-Path $Root "logs\lg_open_${ver}_step1.log"
    if (Test-Path (Join-Path $proj 'Library')) {
        Write-Host "[LgPrepare] $ver step1 skipped (Library exists); use -Fresh"
    } else {
        $a1 = @('-batchmode', '-nographics', '-quit', '-projectPath', $proj) + $unityExtra + @('-logFile', $log1)
        Write-Host "[LgPrepare] $ver step1 start"
        $step1Exit = Invoke-LgUnity -Editor $Entry.Editor -UnityArgs $a1
        Write-Host "[LgPrepare] $ver step1 exit=$step1Exit"
        # 3. ログの抽出
        $rc = Invoke-LgLogScan -Log $log1 -Out (Join-Path $upDir 'step1_open_issues.txt') -Kind 'open'
        if ($rc -ne 0) { Write-Host "[LgPrepare] $ver logscan step1 exit=$rc" }
        if ($step1Exit -ne 0) {
            Write-LgText -Path (Join-Path $upDir 'editor.txt') -Text ("version=$ver`neditor=$($Entry.Editor)`ncommit=$commit`ndate=$((Get-Date).ToString('s'))`nswitches=$($switches -join ' ')`nstep1_exit=$step1Exit`nstep2_exit=not-run`n")
            Write-Host "[LgPrepare] $ver FAIL step1 (see $upDir\step1_open_issues.txt)"
            return $false
        }
    }

    # 4. 差し込み
    Sync-LgBenchFiles -Project $proj
    Write-Host "[LgPrepare] $ver bench files synced"

    # 5. step2: 差し込み後に開く
    $log2 = Join-Path $Root "logs\lg_open_${ver}_step2.log"
    $a2 = @('-batchmode', '-nographics', '-quit', '-projectPath', $proj) + $unityExtra + @('-logFile', $log2)
    Write-Host "[LgPrepare] $ver step2 start"
    $step2Exit = Invoke-LgUnity -Editor $Entry.Editor -UnityArgs $a2
    Write-Host "[LgPrepare] $ver step2 exit=$step2Exit"
    $rc = Invoke-LgLogScan -Log $log2 -Out (Join-Path $upDir 'step2_open_issues.txt') -Kind 'open'
    if ($rc -ne 0) { Write-Host "[LgPrepare] $ver logscan step2 exit=$rc" }

    # 6. 記録(step2 が失敗しても記録は残す)
    $st = & $Git -C $proj status --porcelain -- . ':!Library' ':!Temp' ':!Logs' ':!UserSettings' ':!obj'
    Write-LgText -Path (Join-Path $upDir 'git_status.txt') -Text ((@($st) -join "`n") + "`n")
    $df = & $Git -C $proj diff
    Write-LgText -Path (Join-Path $upDir 'upgrade.diff') -Text ((@($df) -join "`n") + "`n")

    $lock = Join-Path $proj 'Packages\packages-lock.json'
    $pk = @()
    if (Test-Path $lock) {
        $deps = (Get-Content $lock -Raw | ConvertFrom-Json).dependencies
        foreach ($p in $deps.PSObject.Properties) { $pk += "$($p.Name)@$($p.Value.version) $($p.Value.source)" }
    }
    Write-LgText -Path (Join-Path $upDir 'packages_resolved.txt') -Text (($pk -join "`n") + "`n")

    Write-LgText -Path (Join-Path $upDir 'editor.txt') -Text ("version=$ver`neditor=$($Entry.Editor)`ncommit=$commit`ndate=$((Get-Date).ToString('s'))`nswitches=$($switches -join ' ')`nstep1_exit=$step1Exit`nstep2_exit=$step2Exit`n")

    if ($step2Exit -ne 0) {
        Write-Host "[LgPrepare] $ver FAIL step2 (see $upDir\step2_open_issues.txt)"
        return $false
    }
    Write-Host "[LgPrepare] $ver OK"
    return $true
}

$entries = if ($Version -eq 'all') { @($LgVersions) } else { @(Get-LgVersionEntry -Version $Version) }
$failed = 0
foreach ($e in $entries) {
    $ok = Invoke-LgPrepareVersion -Entry $e
    if (-not ($ok | Select-Object -Last 1)) { $failed++ }
}
if ($failed -gt 0) { exit 1 }
