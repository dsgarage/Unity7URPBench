# 波打つ Mesh(#5)の winpc スクリプトの共通設定。各 wave_*.ps1 から dot-source する。
# 作業コピー・エディタ・ffmpeg・後片付けは #2 の cs_common.ps1 をそのまま使う。
. "$PSScriptRoot\cs_common.ps1"

# ビルドの入口(CsBench/Editor/WaveBuild.cs の名前空間・クラス・メソッド)
$WaveBuildMethod = 'Dsgarage.CsBench.Editor.WaveBuild.Build'

# 撮影の方式: dda(Desktop Duplication。ddagrab) か rect(gdigrab でデスクトップの矩形)
$WaveCaptureMode = 'dda'
$WaveCaptureFps = 60

$WaveVariants = @('legacy', 'improved9')

# label / editor / project / backend / GcIncremental('' = 変えない、'0' = 切る)の表
$WaveBuilds = @(
    [pscustomobject]@{ Label = 'u6000_3-mono';         Editor = $Editor6000; Project = 'Projects\CsU6000_3'; Backend = 'Mono';    GcIncremental = '' },
    [pscustomobject]@{ Label = 'u6000_3-il2cpp';       Editor = $Editor6000; Project = 'Projects\CsU6000_3'; Backend = 'IL2CPP';  GcIncremental = '' },
    [pscustomobject]@{ Label = 'u7000_0-coreclr';      Editor = $Editor7000; Project = 'Projects\CsU7000_0'; Backend = 'CoreCLR'; GcIncremental = '' },
    [pscustomobject]@{ Label = 'u7000_0-il2cpp';       Editor = $Editor7000; Project = 'Projects\CsU7000_0'; Backend = 'IL2CPP';  GcIncremental = '' },
    [pscustomobject]@{ Label = 'u6000_3-mono-noinc';   Editor = $Editor6000; Project = 'Projects\CsU6000_3'; Backend = 'Mono';    GcIncremental = '0' },
    [pscustomobject]@{ Label = 'u6000_3-il2cpp-noinc'; Editor = $Editor6000; Project = 'Projects\CsU6000_3'; Backend = 'IL2CPP';  GcIncremental = '0' },
    [pscustomobject]@{ Label = 'u7000_0-il2cpp-noinc'; Editor = $Editor7000; Project = 'Projects\CsU7000_0'; Backend = 'IL2CPP';  GcIncremental = '0' }
)

# 既定の計画に入れる label(インクリメンタル GC を切った構成は入れない)
$WaveDefaultLabels = @('u6000_3-mono', 'u6000_3-il2cpp', 'u7000_0-coreclr', 'u7000_0-il2cpp')

function Get-WaveBuildEntry {
    param([Parameter(Mandatory = $true)][string]$Label)
    $e = $WaveBuilds | Where-Object { $_.Label -eq $Label }
    if (-not $e) { throw "unknown label: $Label" }
    return $e
}

function Get-WaveExePath {
    param([Parameter(Mandatory = $true)][string]$Label)
    return (Join-Path $Root "Builds\wave-$Label\WaveMesh.exe")
}
