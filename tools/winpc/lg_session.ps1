# Session 1(ユーザーのデスクトップ)で動く走行の本体。plan.json の項目ごとにプレイヤーを起動し、撮影の走行では ffmpeg で録画する。
# lg_run.ps1 がタスクスケジューラ経由で呼ぶ。直接は呼ばない。
# 再開: done.flag と frames.csv が両方ある項目は飛ばす。フォルダだけある(途中で止まった)項目は <dir>_incomplete_<日時> に退避してやり直す。
param([Parameter(Mandatory = $true)][string]$RunId)

. "$PSScriptRoot\lg_common.ps1"

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class LgWin {
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint esFlags);
}
'@
[void][LgWin]::SetProcessDPIAware()

$runDir = Join-Path $Root "results-ledgi\$RunId"
$progress = Join-Path $runDir 'progress.log'
# PowerShell 5.1 の ConvertFrom-Json は配列を 1 つの塊で返すので、変数に受けてから展開する
$planRaw = Get-Content (Join-Path $runDir 'plan.json') -Raw | ConvertFrom-Json
$plan = @($planRaw | ForEach-Object { $_ })

function Add-LgProgress([string]$text) {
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

# 画面とシステムを眠らせない(無操作での消灯で表示の同期が外れるのを防ぐ)。終わりに ES_CONTINUOUS だけに戻す
# ES_CONTINUOUS=0x80000000、ES_SYSTEM_REQUIRED=1、ES_DISPLAY_REQUIRED=2
[void][LgWin]::SetThreadExecutionState([uint32]2147483651)
Add-LgProgress "session start items=$($plan.Count) capture_mode=$LgCaptureMode capture_fps=$LgCaptureFps keep_display=1"

$executed = 0
try {
foreach ($it in $plan) {
    $tag = "$($it.label) $($it.case) $($it.mode) r$($it.run)"
    $dir = Join-Path $runDir "raw\$($it.label)\$($it.case)\$($it.mode)_r$($it.run)"

    # 再開: 終わっている項目は飛ばす。途中で止まった跡は退避する
    if ((Test-Path (Join-Path $dir 'done.flag')) -and (Test-Path (Join-Path $dir 'frames.csv'))) {
        Add-LgProgress "$tag skip-done exit=n/a"
        continue
    }
    if (Test-Path $dir) {
        $stamp = Get-Date -Format 'yyyyMMddHHmmss'
        Rename-Item -Path $dir -NewName ((Split-Path $dir -Leaf) + "_incomplete_$stamp")
    }

    $pp = $null
    $ff = $null
    $status = 'no-done-flag'
    $note = ''
    try {
        # 1. 出力フォルダ
        New-Item -ItemType Directory -Force $dir | Out-Null
        $exe = Get-LgExePath -Label $it.label

        # 2. プレイヤーを起動
        if ([int]$it.fullscreen -eq 1) {
            $argl = @('-screen-fullscreen', '1', '-window-mode', 'exclusive', '-screen-width', '1920', '-screen-height', '1080')
        } else {
            $argl = @('-screen-fullscreen', '0', '-screen-width', '1920', '-screen-height', '1080', '-popupwindow')
        }
        $argl += @(
            '-logFile', "$dir\player.log",
            '-lg-out', $dir, '-lg-runid', $RunId, '-lg-label', $it.label,
            '-lg-case', $it.case, '-lg-mode', $it.mode, '-lg-run', "$($it.run)",
            '-lg-warm', "$($it.warm)", '-lg-sec', "$($it.sec)",
            '-lg-vsync', "$($it.vsync)", '-lg-shot', "$($it.shot)"
        )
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
                [void][LgWin]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x43)
                [void][LgWin]::SetForegroundWindow($h)
                Start-Sleep -Seconds 1
            } else { $note += ' no-window' }
            $startMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
            [IO.File]::WriteAllText((Join-Path $dir 'capture_start.txt'), "$startMs")

            $out = Join-Path $dir 'capture.mp4'
            # 窓の実寸(h264 は偶数が要る)。窓が取れなければ 1920x1080 の左上
            $L = 0; $T = 0; $vw = 1920; $vh = 1080
            if ($h -ne [IntPtr]::Zero) {
                $rc = New-Object LgWin+RECT
                [void][LgWin]::GetWindowRect($h, [ref]$rc)
                $w2 = $rc.Right - $rc.Left; $h2 = $rc.Bottom - $rc.Top
                if ($w2 -ge 2 -and $h2 -ge 2) { $L = $rc.Left; $T = $rc.Top; $vw = $w2; $vh = $h2 }
            }
            $vw -= $vw % 2; $vh -= $vh % 2
            if ($LgCaptureMode -eq 'dda') {
                $ffArgs = "-hide_banner -loglevel error -y -f lavfi -i ddagrab=output_idx=0:draw_mouse=0:framerate=$LgCaptureFps`:offset_x=$L`:offset_y=$T`:video_size=$($vw)x$($vh) -c:v h264_nvenc -preset p4 -rc vbr -cq 20 -b:v 0 -g 120 `"$out`""
            } else {
                $ffArgs = "-hide_banner -loglevel error -y -f gdigrab -framerate $LgCaptureFps -draw_mouse 0 -offset_x $L -offset_y $T -video_size $($vw)x$($vh) -i desktop -c:v h264_nvenc -preset p4 -rc vbr -cq 20 -b:v 0 -g 60 -pix_fmt yuv420p `"$out`""
            }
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
    Add-LgProgress "$tag $status exit=$exit$note"
    # 7. 冷却: 15 秒。実行した項目が 8 の倍数になるたびに 60 秒休む
    $executed++
    Start-Sleep -Seconds 15
    if ($executed % 8 -eq 0) { Start-Sleep -Seconds 60 }
}

} finally {
    [void][LgWin]::SetThreadExecutionState([uint32]2147483648)
}

# 8. 完了の印
[IO.File]::WriteAllText((Join-Path $runDir 'ALL_DONE'), [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds().ToString())
Add-LgProgress 'session end'
