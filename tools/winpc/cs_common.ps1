# C# の書き方の計測(#2)の winpc スクリプトの共通設定。各 cs_*.ps1 から dot-source する。
# #1 の作業コピー(C:\Users\dsgar\U7B)とぶつからないよう、#2 は別の作業コピー U7C を使う。
[Console]::OutputEncoding = [Text.Encoding]::UTF8

$Root = 'C:\Users\dsgar\U7C'
# 既存の venv(matplotlib 入り)を使うだけで、中身は変えない
$Py = 'C:\Users\dsgar\U7B\.venv\Scripts\python.exe'
$Ffmpeg = 'C:\Users\dsgar\AppData\Local\Microsoft\WinGet\Links\ffmpeg.exe'
$Git = 'git'

$Editor6000 = 'C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe'
$Editor7000 = 'C:\Program Files\Unity\Hub\Editor\7000.0.0a23\Editor\Unity.exe'

# 撮影の方式: title(ウィンドウのタイトルで取る) か rect(デスクトップの矩形で取る)。W5 で黒い画面なら rect に変える
$CaptureMode = 'title'
$WindowTitle = 'CsBench'

# ビルドの入口(CsBench/Editor/CsBenchBuild.cs の名前空間・クラス・メソッド)
$CsBuildMethod = 'Dsgarage.CsBench.Editor.CsBenchBuild.Build'

# label / editor / project / backend の表
$CsBuilds = @(
    [pscustomobject]@{ Label = 'u6000_3-mono';    Editor = $Editor6000; Project = 'Projects\CsU6000_3'; Backend = 'Mono' },
    [pscustomobject]@{ Label = 'u6000_3-il2cpp';  Editor = $Editor6000; Project = 'Projects\CsU6000_3'; Backend = 'IL2CPP' },
    [pscustomobject]@{ Label = 'u7000_0-coreclr'; Editor = $Editor7000; Project = 'Projects\CsU7000_0'; Backend = 'CoreCLR' },
    [pscustomobject]@{ Label = 'u7000_0-il2cpp';  Editor = $Editor7000; Project = 'Projects\CsU7000_0'; Backend = 'IL2CPP' }
)

function Get-CsBuildEntry {
    param([Parameter(Mandatory = $true)][string]$Label)
    $e = $CsBuilds | Where-Object { $_.Label -eq $Label }
    if (-not $e) { throw "unknown label: $Label" }
    return $e
}

function Get-CsExePath {
    param([Parameter(Mandatory = $true)][string]$Label)
    return (Join-Path $Root "Builds\cs-$Label\CsBench.exe")
}

# Session 0 に残った Unity.Licensing.Client を止める(Session 1 のユーザーのものには触らない)
function Stop-CsSessionZeroLicensing {
    Get-Process -Name 'Unity.Licensing.Client' -ErrorAction SilentlyContinue |
        Where-Object { $_.SessionId -eq 0 } |
        ForEach-Object { try { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue } catch { } }
}

# ビルドの後片付け: ビルド開始より後に起動した Session 0 の dotnet / VBCSCompiler のうち、
# パスが当該エディタの Editor\Data\ の配下のものだけ止める。あわせて Session 0 の Unity.Licensing.Client も止める
function Stop-CsBuildLeftovers {
    param([Parameter(Mandatory = $true)][datetime]$Since, [Parameter(Mandatory = $true)][string]$EditorExe)
    $dataDir = (Join-Path (Split-Path $EditorExe) 'Data') + '\'
    Get-Process -Name 'dotnet', 'VBCSCompiler' -ErrorAction SilentlyContinue | Where-Object {
        try {
            $_.SessionId -eq 0 -and $_.StartTime -gt $Since -and $_.Path -and $_.Path.StartsWith($dataDir, [StringComparison]::OrdinalIgnoreCase)
        } catch { $false }
    } | ForEach-Object { try { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue } catch { } }
    Stop-CsSessionZeroLicensing
}
