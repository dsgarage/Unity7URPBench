# Session 1(ユーザーのデスクトップ)で動く走行の本体。plan.json の項目ごとにプレイヤーを起動し、撮影の走行では ffmpeg で録画する。
# cs_run.ps1 がタスクスケジューラ経由で呼ぶ。直接は呼ばない。
param([Parameter(Mandatory = $true)][string]$RunId)

. "$PSScriptRoot\cs_common.ps1"

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class CsWin {
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
}
'@
[void][CsWin]::SetProcessDPIAware()

$runDir = Join-Path $Root "results-cs\$RunId"
$progress = Join-Path $runDir 'progress.log'
# PowerShell 5.1 の ConvertFrom-Json は配列を 1 つの塊で返すので、変数に受けてから展開する
$planRaw = Get-Content (Join-Path $runDir 'plan.json') -Raw | ConvertFrom-Json
$plan = @($planRaw | ForEach-Object { $_ })

function Add-CsProgress([string]$text) {
    $utc = [DateTime]::UtcNow.ToString('s')
    Add-Content -Path $progress -Value "$utc $text" -Encoding UTF8
}

function Stop-Capture($ff) {
    if (-not $ff) { return }
    try {
        $ff.StandardInput.Write('q')
        $ff.StandardInput.Flush()
    } catch { }
    if (-not $ff.WaitForExit(10000)) { try { $ff.Kill() } catch { } }
}

Add-CsProgress "session start items=$($plan.Count) capture_mode=$CaptureMode"

foreach ($it in $plan) {
    $tag = "$($it.label) $($it.mode) r$($it.run)"
    $pp = $null
    $ff = $null
    $status = 'no-done-flag'
    $note = ''
    try {
        # 1. 出力フォルダ
        $dir = Join-Path $runDir "raw\$($it.label)\$($it.mode)_r$($it.run)"
        New-Item -ItemType Directory -Force $dir | Out-Null
        $exe = Get-CsExePath -Label $it.label

        # 2. プレイヤーを起動
        $argl = @(
            '-screen-fullscreen', '0', '-screen-width', '1920', '-screen-height', '1080', '-popupwindow',
            '-logFile', "$dir\player.log",
            '-cs-out', $dir, '-cs-runid', $RunId, '-cs-label', $it.label,
            '-cs-mode', $it.mode, '-cs-run', "$($it.run)",
            '-cs-screenshots', "$($it.screenshots)", '-cs-present-sec', "$($it.present_sec)",
            '-cs-timecap', "$($it.timecap)"
        )
        if ($it.sizes) { $argl += @('-cs-sizes', "$($it.sizes)") }
        # 撮影の走行では、u6000_3-mono 以外に mono の 1 周目の従来の書き方を参照の線として渡す
        if ($it.mode -eq 'capture' -and $it.label -ne 'u6000_3-mono') {
            $ref = Join-Path $runDir 'raw\u6000_3-mono\measure_r1\cells.csv'
            if (Test-Path $ref) { $argl += @('-cs-ref', $ref) }
        }
        $pp = Start-Process -FilePath $exe -ArgumentList $argl -PassThru
        $null = $pp.Handle

        # 3. 撮影の走行: 窓が出るのを待ち、前面に出し、ffmpeg を起動
        if ($it.mode -eq 'capture') {
            $deadline = (Get-Date).AddSeconds(15)
            $h = [IntPtr]::Zero
            while ((Get-Date) -lt $deadline) {
                $pp.Refresh()
                if ($pp.MainWindowHandle -ne [IntPtr]::Zero) { $h = $pp.MainWindowHandle; break }
                Start-Sleep -Milliseconds 500
            }
            if ($h -ne [IntPtr]::Zero) {
                # タスクスケジューラ経由の裏のプロセスは前面ロックで SetForegroundWindow が効かないので、最前面固定(TOPMOST)にする
                # HWND_TOPMOST=-1、SWP_NOSIZE(1)|SWP_NOMOVE(2)|SWP_SHOWWINDOW(0x40)
                [void][CsWin]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x43)
                [void][CsWin]::SetForegroundWindow($h)
                Start-Sleep -Seconds 1
            } else { $note += ' no-window' }
            $startMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
            [IO.File]::WriteAllText((Join-Path $dir 'capture_start.txt'), "$startMs")

            $out = Join-Path $dir 'capture.mp4'
            $ffArgs = '-hide_banner -loglevel error -y -f gdigrab -framerate 30 -draw_mouse 0 '
            if ($CaptureMode -eq 'rect' -and $h -ne [IntPtr]::Zero) {
                $rc = New-Object CsWin+RECT
                [void][CsWin]::GetWindowRect($h, [ref]$rc)
                # 窓が 1920x1080 でなければ実寸を使う(h264 は偶数が要る)
                $vw = $rc.Right - $rc.Left; $vh = $rc.Bottom - $rc.Top
                if ($vw -lt 2 -or $vh -lt 2) { $vw = 1920; $vh = 1080 }
                $vw -= $vw % 2; $vh -= $vh % 2
                $ffArgs += "-offset_x $($rc.Left) -offset_y $($rc.Top) -video_size $($vw)x$($vh) -i desktop "
            } else {
                $ffArgs += "-i title=$WindowTitle "
            }
            $ffArgs += "-c:v h264_nvenc -preset p4 -rc vbr -cq 20 -b:v 0 -g 60 -pix_fmt yuv420p `"$out`""
            $psi = New-Object Diagnostics.ProcessStartInfo
            $psi.FileName = $Ffmpeg
            $psi.Arguments = $ffArgs
            $psi.UseShellExecute = $false
            $psi.RedirectStandardInput = $true
            $psi.CreateNoWindow = $true
            $ff = [Diagnostics.Process]::Start($psi)
        }

        # 4. done.flag・プロセスの終了・時間切れを待つ(done.flag の後 30 秒たっても残っていたら Kill)
        $doneFlag = Join-Path $dir 'done.flag'
        $limit = [double]$it.timeout_min * 60
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $doneAt = $null
        while ($true) {
            if (Test-Path $doneFlag) {
                if (-not $doneAt) { $doneAt = Get-Date }
                if ($pp.HasExited) { $status = 'ok'; break }
                if (((Get-Date) - $doneAt).TotalSeconds -ge 30) {
                    try { $pp.Kill() } catch { }
                    $status = 'ok'; $note += ' exit-hang'; break
                }
            } elseif ($pp.HasExited) {
                $status = 'no-done-flag'; break
            }
            if ($sw.Elapsed.TotalSeconds -ge $limit) {
                try { $pp.Kill() } catch { }
                $status = 'timeout'; break
            }
            Start-Sleep -Seconds 1
        }
        [void]$pp.WaitForExit(5000)
    } catch {
        $status = 'error'
        $note += " $($_.Exception.Message)"
        if ($pp -and -not $pp.HasExited) { try { $pp.Kill() } catch { } }
    } finally {
        # 5. 録画を止める(標準入力に q。10 秒で終わらなければ Kill)
        Stop-Capture $ff
    }
    $exit = if ($pp -and $pp.HasExited) { $pp.ExitCode } else { 'n/a' }
    # 6. progress.log に 1 行
    Add-CsProgress "$tag $status exit=$exit$note"
    # 7. 冷却
    Start-Sleep -Seconds 20
}

# 8. 完了の印
[IO.File]::WriteAllText((Join-Path $runDir 'ALL_DONE'), [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds().ToString())
Add-CsProgress 'session end'
