# LED パネルの GI(#7)の winpc スクリプトの共通設定。各 lg_*.ps1 から dot-source する。
# 作業コピー(U7C)・エディタ・ffmpeg・後片付けは #2 の cs_common.ps1 をそのまま使う。
. "$PSScriptRoot\cs_common.ps1"

# 元リポジトリの作業コピーの置き場所。U7C の外に置く(cs_sync の checkout -f や git status の雑音から離すため)
$LgProjRoot = 'C:\Users\dsgar\U7L'

# 固定値(url / commit など)の唯一の置き場所
$LgBenchSrc = Join-Path $Root 'LedGiBench'
$LgUpstream = Get-Content (Join-Path $LgBenchSrc 'upstream.json') -Raw | ConvertFrom-Json

# ビルドの入口(LedGiBench/Editor/LgBuild.cs の名前空間・クラス・メソッド)
$LgBuildMethod = 'U7Bench.Editor.LgBuild.Build'

# 撮影の方式: dda(Desktop Duplication。ddagrab) か rect(gdigrab でデスクトップの矩形)
$LgCaptureMode = 'dda'
$LgCaptureFps = 60

# 版の表(Project は $LgProjRoot からの相対)
$LgVersions = @(
    [pscustomobject]@{ Version = 'u6000_3'; Editor = $Editor6000; Project = 'u6000_3' },
    [pscustomobject]@{ Version = 'u7000_0'; Editor = $Editor7000; Project = 'u7000_0' }
)

# label / version / editor / project / backend の表
$LgBuilds = @(
    [pscustomobject]@{ Label = 'u6000_3-mono';    Version = 'u6000_3'; Editor = $Editor6000; Project = 'u6000_3'; Backend = 'Mono' },
    [pscustomobject]@{ Label = 'u6000_3-il2cpp';  Version = 'u6000_3'; Editor = $Editor6000; Project = 'u6000_3'; Backend = 'IL2CPP' },
    [pscustomobject]@{ Label = 'u7000_0-coreclr'; Version = 'u7000_0'; Editor = $Editor7000; Project = 'u7000_0'; Backend = 'CoreCLR' },
    [pscustomobject]@{ Label = 'u7000_0-il2cpp';  Version = 'u7000_0'; Editor = $Editor7000; Project = 'u7000_0'; Backend = 'IL2CPP' }
)

# ケース(id は LgCases.cs と tools/ledgi/__init__.py と同じ。tests/test_ledgi_cases.py で一致を確かめる)
$LgMeasureCases = @('set-merged', 'set-shadow', 'set-mask', 'set-shadow-fog', 'arena-mask', 'arena-mask-fog')
$LgShotOnlyCases = @('min-volume')

# 撮影(並べた動画)に使う構成とケース
$LgCaptureLabels = @('u6000_3-mono', 'u7000_0-coreclr')
$LgCaptureCases = @('set-shadow-fog', 'arena-mask-fog', 'set-shadow')

function Get-LgBuildEntry {
    param([Parameter(Mandatory = $true)][string]$Label)
    $e = $LgBuilds | Where-Object { $_.Label -eq $Label }
    if (-not $e) { throw "unknown label: $Label" }
    return $e
}

function Get-LgVersionEntry {
    param([Parameter(Mandatory = $true)][string]$Version)
    $e = $LgVersions | Where-Object { $_.Version -eq $Version }
    if (-not $e) { throw "unknown version: $Version" }
    return $e
}

function Get-LgExePath {
    param([Parameter(Mandatory = $true)][string]$Label)
    return (Join-Path $Root "Builds\lg-$Label\LedGiBench.exe")
}

function Get-LgProject {
    param([Parameter(Mandatory = $true)][string]$Version)
    $v = Get-LgVersionEntry -Version $Version
    return (Join-Path $LgProjRoot $v.Project)
}

# BOM なし UTF-8 でテキストを書く(親フォルダも作る)
function Write-LgText {
    param([Parameter(Mandatory = $true)][string]$Path, [AllowEmptyString()][string]$Text = '')
    New-Item -ItemType Directory -Force (Split-Path $Path -Parent) | Out-Null
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding $false))
}

# 計測用の C#(LedGiBench\Runtime / Editor)を作業コピーの Assets\U7Bench\ に差し込む。.meta は Unity が作る物なので残す
function Sync-LgBenchFiles {
    param([Parameter(Mandatory = $true)][string]$Project)
    foreach ($sub in 'Runtime', 'Editor') {
        $src = Join-Path $LgBenchSrc $sub
        $dst = Join-Path $Project "Assets\U7Bench\$sub"
        robocopy $src $dst /MIR /XF *.meta /NJH /NJS /NP | Out-Host
        if ($LASTEXITCODE -ge 8) { throw "robocopy failed ($LASTEXITCODE): $src -> $dst" }
    }
    $global:LASTEXITCODE = 0
}

# Unity を起動して終わりを待つ。終了コードを返す。Start-Process -Wait は使わない(wave_build と同じ理由)
function Invoke-LgUnity {
    param(
        [Parameter(Mandatory = $true)][string]$Editor,
        [Parameter(Mandatory = $true)][string[]]$UnityArgs,
        [int]$TimeoutMs = 3600000
    )
    $t0 = Get-Date
    $p = Start-Process -FilePath $Editor -ArgumentList $UnityArgs -PassThru -NoNewWindow
    $null = $p.Handle   # ExitCode を取れるようにハンドルを保持する
    if (-not $p.WaitForExit($TimeoutMs)) { $p.Kill(); $p.WaitForExit() }
    $code = $p.ExitCode
    Stop-CsBuildLeftovers -Since $t0 -EditorExe $Editor
    return $code
}

# エディタ・ビルドのログからエラーと警告を抜き出して $Out に書く(tools\ledgi\logscan.py)。logscan の終了コードを返す
function Invoke-LgLogScan {
    param(
        [Parameter(Mandatory = $true)][string]$Log,
        [Parameter(Mandatory = $true)][string]$Out,
        [string]$Kind = 'open'
    )
    Push-Location (Join-Path $Root 'tools')
    try {
        & $Py -m ledgi.logscan $Log $Out --kind $Kind | Out-Host
        return $LASTEXITCODE
    } finally {
        Pop-Location
    }
}

# 作業コピーの packages-lock.json から、パッケージの版を引く(無ければ空文字)
function Get-LgPackageVersion {
    param([Parameter(Mandatory = $true)][string]$Project, [Parameter(Mandatory = $true)][string]$Package)
    $lock = Join-Path $Project 'Packages\packages-lock.json'
    if (-not (Test-Path $lock)) { return '' }
    $deps = (Get-Content $lock -Raw | ConvertFrom-Json).dependencies
    $p = $deps.PSObject.Properties | Where-Object { $_.Name -eq $Package } | Select-Object -First 1
    if ($p) { return "$($p.Value.version)" }
    return ''
}
