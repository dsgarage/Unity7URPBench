# LED パネルの GI を 6000.3 と 7000.0 で比べる(Issue #7)

LED パネルを光源にする GI のサンプルを、Unity 6000.3 と 7000.0 アルファで同じ条件で動かし、(1) アップグレードで出るエラーと警告、(2) CPU / GPU 時間、(3) 見た目の差を記録します。

このページは仕様と読み方の説明です。**測っていない数値は書きません。** 「〜の可能性がある」と書いてあるものは仮説で、計測の結果が出るまで事実として扱いません。

## 出典

- 元のリポジトリ: Yothuba3/unity-led-gi(作者 Yothuba3、ライセンス MIT)
- URL: https://github.com/Yothuba3/unity-led-gi
- 固定する commit: `cbbbfa227179fc037eafa3fdb1ba08d2f0ed92fe`(2026-12-07 03:23:58 +09:00)
- 元の環境: Unity 6000.3.27f2、URP 17.3.0
- url と commit の唯一の置き場所は `LedGiBench/upstream.json` です。元のコードはこのリポジトリに入れず、winpc の作業コピーに clone します

## 比べる構成

| label | Unity | スクリプトの実行環境 |
|---|---|---|
| `u6000_3-mono` | 6000.3.28f1 | Mono |
| `u6000_3-il2cpp` | 6000.3.28f1 | IL2CPP |
| `u7000_0-coreclr` | 7000.0.0a23 | CoreCLR |
| `u7000_0-il2cpp` | 7000.0.0a23 | IL2CPP |

- 7000.0 は**アルファ版**です。数値も挙動も、正式版では変わる可能性があります
- 描画は両方とも URP、グラフィックス API は D3D11 に固定します。Graphics Jobs は各版の既定のままにして、`lg_build.json` と `meta.json` に記録します
- 元のコードは 6000.3.27f2 で作られているため、6000.3.28f1 は patch 更新です。7000 は大きく版が違うので、アップグレードの記録が主な見どころになります

## 作業コピーと差し込み

- `C:\Users\dsgar\U7L\u6000_3` と `C:\Users\dsgar\U7L\u7000_0` に、元リポジトリを別々に clone します(U7C の外。`cs_sync` の `checkout -f` や git status の雑音から離すため)
- 計測用の C# は `LedGiBench\Runtime\*.cs` を `Assets\U7Bench\Runtime\` に、`LedGiBench\Editor\*.cs` を `Assets\U7Bench\Editor\` に robocopy で差し込みます。元のコードに asmdef が無く、Assembly-CSharp に入るため package 方式は使いません
- 元のコードは書き換えません。作業コピーに入る変更は次の 3 種類だけで、`git diff` / `git status` で記録します
  1. Unity が開いたときに自動で書き換えるもの(ProjectVersion、manifest、パッケージの lock など)
  2. `Assets/U7Bench/` の追加
  3. ビルドの入口が書き換える PlayerSettings / GraphicsSettings(Always Included に Hidden のシェーダー 2 本を追加、`enableFrameTimingStats=1`、D3D11、バックエンド)

## アップグレードの記録(`lg_prepare.ps1`)

各版でプロジェクトを 2 回開きます。1 回目(step1)は元リポジトリだけ、2 回目(step2)は計測用の C# を差し込んだあとです。こうすると、アップグレードで出たエラーと警告を、計測用コードの影響と分けて記録できます。

`results-ledgi/upgrade/<版>/` に次を置きます。

| ファイル | 内容 |
|---|---|
| `step1_open_issues.txt` / `step2_open_issues.txt` | エディタのログから抜き出したエラーと警告(全文) |
| `git_status.txt` | 作業コピーの変更されたファイルの一覧 |
| `upgrade.diff` | 追跡中のファイルの全文 diff |
| `packages_resolved.txt` | 解決されたパッケージ(`name@version source`) |
| `editor.txt` | 版、エディタのパス、commit、日時、使ったスイッチ、step1 / step2 の終了コード |

- ビルドのエラーと警告は `results-ledgi/upgrade/build_<label>_issues.txt` に出ます
- 完全なエディタのログは winpc の `logs\` に置き、exia へ送ります(git の対象外)
- step1 が失敗したときは、止まってエラーを見せます。`-AcceptApiUpdate`(元のスクリプトを自動で書き換える)と `-ManifestFix`(URP の版をエディタ同梱に合わせ、`com.unity.pipeline` を manifest から外す)を使うかどうかは人が決めます。使う場合は両版に同じ修正をかけ、記事には修正の内容を書きます
- やり直しは `-Fresh` です。既存の作業コピーは削除せず `<proj>_old_<日時>` に改名します

## ケース

| id | シーン | debugMode | shadowed | 霧 | 計測 | 撮影 | 録画 |
|---|---|---|---|---|---|---|---|
| `set-merged` | LedGiSampleSet | 0 | false | なし | ○ | ○ | |
| `set-shadow` | LedGiSampleSet | 5 | true | なし | ○ | ○ | ○ |
| `set-mask` | LedGiSampleSet | 7 | true | なし | ○ | ○ | |
| `set-shadow-fog` | LedGiSampleSet | 5 | true | あり | ○ | ○ | ○ |
| `arena-mask` | LedGiSampleArena | 7 | true | なし | ○ | ○ | |
| `arena-mask-fog` | LedGiSampleArena | 7 | true | あり | ○ | ○ | ○ |
| `min-volume` | LedGiSample | 0(Volume) | — | — | | ○(撮影のみ) | |

- id は `LgCases.cs`、`lg_common.ps1`、`tools/ledgi/__init__.py` で同じです(`tools/tests/test_ledgi_cases.py` で一致を確かめます)
- 省いたもの(`-Cases` で後から足せるのは計測のケースの範囲です)
  - mode 6(影なしのパネル別): Merged と Shadow の中間で、差は set-merged と set-shadow の比較で読めるため
  - mode 4 / 3(比較用の基準): GI の手法そのものではなく、版の比較が目的のため
  - Arena の mode 5: Arena の既定は mask で、重さが 1 ケースだけ突出するため
  - set-mask-fog: 霧の負荷は set-shadow と set-shadow-fog の差で読めるため
  - 最小シーンの計測: パネル 1 枚・影なしで GPU 負荷が小さく、記事の比較対象として弱いため(見た目の比較だけ行う)

## 時刻の固定

時間で動く物(パターンの時刻と Set の動き)は、計測側の時計で全部動かします。シーンの時刻は WARM の始まりからの実時間で、どの構成でも RUN の開始から x 秒後には同じ姿勢になります。これで走行の中身を構成どうしでそろえ、並べた動画の左右の動きをそろえます。スクリーンショットは決めた時刻(T = 4 秒 / 11 秒、`shot_t04.png` / `shot_t11.png`)で時刻を止めて撮ります。画面に HUD は出しません。

## 計測の流れ

- 4 構成 × 6 ケースを 2 周、各 30 秒(warm 5 秒)、垂直同期オフ、1920x1080、D3D11 です。周ごとに構成の順を回し、奇数の周はケースを逆順にします
- 撮影(`shot`)は 1 周目の計測の走行と、`min-volume`(構成ごとに 1 回)で行います
- 録画(`capture`)は `u6000_3-mono` と `u7000_0-coreclr` の 2 構成 × `set-shadow-fog`、`arena-mask-fog`、`set-shadow` です。窓のまま、ddagrab と h264_nvenc で 60fps です(`-NoCapture` で省けます)
- 項目ごとに 15 秒、8 項目ごとに 60 秒の冷却を入れます
- `-Quick` は 1 周、warm 2 秒、計測 8 秒、ケースは `set-merged, set-shadow-fog, arena-mask`、録画は `set-shadow-fog` だけです(動作確認用)
- `-ExclusiveFullscreen` は、窓のままで fps が表示の周期に張り付いたとき(`vsync_suspect`)の予備で、計測の項目だけ排他の全画面で起動します

## 出力と列の意味

`results-ledgi\<runid>\raw\<label>\<case>\<mode>_r<k>\` に、`frames.csv`、`ftm.csv`、`events.csv`、`meta.json`、`player.log`、`shot_t04.png`、`shot_t11.png`、`done.flag`(録画の走行ではさらに `capture.mp4`、`capture_start.txt`)を置きます。

- `frames.csv`: Update の先頭から次の Update の先頭までを 1 行にした `frame_ms` と、そのときのシーンの時刻 `scene_t`
- `ftm.csv`: FrameTimingManager が返す値。`cpu_frame_ms`、`cpu_main_ms`、`cpu_render_ms`、`present_wait_ms`、`gpu_ms`(GPU 時間が取れないフレームは 0)
- `meta.json`: 走行の条件と、読み返した設定(`applied_*`)、画面・描画・FrameTiming の対応状況

後処理(`lg_post.ps1`)の出力:

| ファイル | 内容 |
|---|---|
| `ledgi_runs.csv` | 計測の 1 項目 = 1 行 |
| `ledgi_aggregate.csv` | 構成 × ケースごとの中央値・最小・最大(invalid の走行は除く) |
| `ledgi_compare.csv` | 版の比較(mono→coreclr と il2cpp→il2cpp) |
| `ledgi_imgdiff.csv`、`sheets/` | 版の比較とバックエンドの比較の画像の差 |
| `charts/` | GPU 時間・CPU(main)時間・fps の棒グラフと、ケースごとの時系列 |
| `compare_<case>.mp4` | 左 6000.3 Mono、右 7000.0 CoreCLR の並べた動画 |
| `checks.txt` | 検査。最後の行が `ng_total=<n>` |

`checks.txt` で NG になる主な項目: 終了の印が無い、配列の溢れ、FrameTiming が使えない、GPU 時間の有効率が 0.9 未満、画面が 1920x1080 でない、API が Direct3D11 でない、設定の読み返しが表と違う、シーン上の部品が見つからない、Hidden のシェーダーが見つからない、スクリーンショットが無い、プレイヤーのログに例外がある。`vsync_suspect` と、同じ版の中のバックエンド違いで画像の差が大きい場合は WARN で、`ng_total` に数えません。

## 再計測の手順

[README の手順](../README.md) のとおりです。別の RunId で `lg_run.ps1 -RunId <新しい id>` を実行し、`lg_status.ps1` で `ALL_DONE=True` を待ち、`lg_post.ps1` で後処理します。元リポジトリの作業コピーを作り直すときは `lg_prepare.ps1 -Fresh` を使います。

## 仮説と実測の区別

- 6000.3 と 7000 で GPU 時間や見た目に差が出るかどうかは、ledgi-main-1 で測りました(下の「結果」)
- FrameTimingManager の GPU 時間は、両版・両バックエンドで取れました(`checks.txt` の `gpu_valid` が OK)

## 結果

### 計測の条件

- run id: `ledgi-main-1`(2026-12-07 に計測)
- 4 構成(`u6000_3-mono`、`u6000_3-il2cpp`、`u7000_0-coreclr`、`u7000_0-il2cpp`)× 6 ケース、各ケース 2 周 × 30 秒(warm 5 秒)、1920x1080、D3D11、垂直同期オフ
- 環境(`env.json`): CPU は 13th Gen Intel Core i7-13700K、GPU は NVIDIA GeForce RTX 4060 Ti(ドライバ 32.0.16.1088)、OS は Windows 10 Home 10.0.19045、電源設定は高パフォーマンス。URP は 6000.3 側が 17.3.0、7000 側が 17.7.0 です
- 検査(`checks.txt`)は `ng_total=0` です。項目は `missing_done_flag`、`frames_overflow`、`ftm_overflow`、`ftm_supported`、`gpu_valid`、`screen`、`graphics_device`、`applied`、`stage`、`motion_driven`、`volume`、`shaders`、`shots`、`player_log` で、すべて OK でした
- 表の数値は 2 周の中央値で、小数 3 桁に丸めています。括弧の中は 2 周の最小〜最大です(`ledgi_aggregate.csv`)

### 見た目

`ledgi_imgdiff.csv` の 56 組(7 ケース × 撮影 2 時刻 × 版の比較とバックエンドの比較)は、すべて `status=ok` でした。

- 版の比較(6000.3 Mono ↔ 7000 CoreCLR、6000.3 IL2CPP ↔ 7000 IL2CPP): `mean_abs` の最大は 1.35e-5(0〜1 の尺度、set-shadow の T = 11 秒)。6000.3 IL2CPP と 7000 IL2CPP の組は、全ケース・全時刻で 0 です
- バックエンドの比較(同じ版の中): 最大は同じく 1.35e-5(6000.3 の Mono ↔ IL2CPP、set-shadow の T = 11 秒)です。7000 の CoreCLR ↔ IL2CPP で 0 でなかったのは set-merged の T = 4 秒だけで、値は 9.6e-7 でした
- 差が出た組はどれも Mono か CoreCLR のビルドを含み、IL2CPP どうしの比較は 0 です。差の大きさは 1e-5 程度なので、版の違いによる見た目の変化は見つかっていません

比較画像は [`results-ledgi/ledgi-main-1/sheets/`](../results-ledgi/ledgi-main-1/sheets/) にあります。全ケースを並べた [`overview_t11.jpg`](../results-ledgi/ledgi-main-1/sheets/overview_t11.jpg) と、ケースごとの `<case>_t04.jpg` / `<case>_t11.jpg` です。

### GPU 時間(p50)

FrameTimingManager の GPU 時間の p50 です(ms)。「比」は 6000.3 に対する 7000 の値で、default は Mono → CoreCLR、il2cpp は IL2CPP → IL2CPP です(`ledgi_compare.csv`)。

| ケース | 6000.3 Mono | 6000.3 IL2CPP | 7000 CoreCLR | 7000 IL2CPP | 比(default) | 比(il2cpp) |
|---|---|---|---|---|---|---|
| set-merged | 0.172 (0.162-0.183) | 0.183 (0.183-0.183) | 0.189 (0.189-0.189) | 0.189 (0.189-0.189) | 1.096 | 1.033 |
| set-shadow | 2.060 (1.998-2.122) | 1.996 (1.988-2.003) | 2.058 (1.992-2.124) | 2.129 (2.129-2.129) | 0.999 | 1.067 |
| set-mask | 0.897 (0.881-0.913) | 0.825 (0.735-0.914) | 0.830 (0.751-0.909) | 0.825 (0.740-0.910) | 0.925 | 1.001 |
| set-shadow-fog | 4.164 (4.153-4.175) | 4.175 (4.168-4.182) | 4.078 (4.017-4.139) | 4.187 (4.181-4.192) | 0.979 | 1.003 |
| arena-mask | 2.752 (2.670-2.835) | 2.790 (2.693-2.886) | 2.649 (2.634-2.664) | 2.737 (2.604-2.870) | 0.962 | 0.981 |
| arena-mask-fog | 4.800 (4.683-4.916) | 4.700 (4.663-4.737) | 4.848 (4.708-4.989) | 4.794 (4.727-4.861) | 1.010 | 1.020 |

- 比は 0.925〜1.096 に散りますが、1 を超える組も下回る組もあり、一方向の傾向は見えません
- 12 組のうち 7 組は、6000.3 と 7000 の 2 周の範囲が重なっています。例として arena-mask-fog の CoreCLR は周ごとに 4.708 と 4.989 で、6000.3 Mono との差(0.048 ms)より周回の間の差のほうが大きい値です
- 範囲が重ならなかった 5 組(set-merged の 2 組、set-shadow の il2cpp、set-shadow-fog の default、arena-mask の default)の差は 0.006〜0.133 ms です。このうち set-merged は 0.2 ms 前後の小さい値で、差は 0.006〜0.017 ms です。周回が 2 回だけなので、範囲は実際より狭く出ている可能性があります
- 以上から、このケースの範囲では、6000.3 と 7000 で GPU 時間に一方向の差は見えず、変わらないと考えています

### CPU メインスレッド時間(p50)

FrameTimingManager の `cpu_main_ms` の p50 です(ms)。比の見方は GPU 時間と同じです。

| ケース | 6000.3 Mono | 6000.3 IL2CPP | 7000 CoreCLR | 7000 IL2CPP | 比(default) | 比(il2cpp) |
|---|---|---|---|---|---|---|
| set-merged | 0.261 (0.230-0.291) | 0.279 (0.278-0.279) | 0.236 (0.236-0.237) | 0.285 (0.285-0.286) | 0.908 | 1.025 |
| set-shadow | 0.490 (0.488-0.492) | 0.477 (0.473-0.481) | 0.420 (0.420-0.421) | 0.468 (0.467-0.468) | 0.858 | 0.980 |
| set-mask | 0.530 (0.529-0.530) | 0.515 (0.510-0.520) | 0.472 (0.470-0.475) | 0.502 (0.501-0.504) | 0.892 | 0.976 |
| set-shadow-fog | 0.592 (0.589-0.595) | 0.577 (0.573-0.582) | 0.513 (0.509-0.517) | 0.556 (0.549-0.562) | 0.867 | 0.962 |
| arena-mask | 0.698 (0.693-0.704) | 0.663 (0.659-0.668) | 0.626 (0.625-0.627) | 0.655 (0.651-0.660) | 0.896 | 0.988 |
| arena-mask-fog | 0.827 (0.817-0.837) | 0.802 (0.802-0.803) | 0.750 (0.748-0.753) | 0.782 (0.782-0.782) | 0.907 | 0.974 |

- CoreCLR は Mono より、6 ケースすべてで 9〜14% 短くなりました(比 0.858〜0.908)。2 周の範囲も重なっていません
- IL2CPP どうしの比は 0.962〜1.025 で、ほぼ同じです
- 絶対値は 0.24〜0.83 ms です。フレーム時間(GPU 時間は 0.17〜4.8 ms)に対して小さく、fps には表れていません。`fps_avg` の比は default が 0.967〜1.029、il2cpp が 0.949〜1.040 でした(下のグラフを参照)

### グラフ

- [GPU 時間(p50)](../results-ledgi/ledgi-main-1/charts/gpu_ms_p50.png)
- [CPU メインスレッド時間(p50)](../results-ledgi/ledgi-main-1/charts/cpu_main_ms_p50.png)
- [fps(平均)](../results-ledgi/ledgi-main-1/charts/fps_avg.png)
- ケースごとの時系列: [set-merged](../results-ledgi/ledgi-main-1/charts/timeline_set-merged.png)、[set-shadow](../results-ledgi/ledgi-main-1/charts/timeline_set-shadow.png)、[set-mask](../results-ledgi/ledgi-main-1/charts/timeline_set-mask.png)、[set-shadow-fog](../results-ledgi/ledgi-main-1/charts/timeline_set-shadow-fog.png)、[arena-mask](../results-ledgi/ledgi-main-1/charts/timeline_arena-mask.png)、[arena-mask-fog](../results-ledgi/ledgi-main-1/charts/timeline_arena-mask-fog.png)

### Unity 7 へのアップグレードで分かったこと

記録は `results-ledgi/upgrade/` にあります。スイッチ(`-AcceptApiUpdate` / `-ManifestFix`)は使っていません(`editor.txt` の `switches` が空)。

- エラーは 0 でした(step1 / step2 とも `errors=0`、終了コード 0)
- 元のコードに出た警告は CS0618 です。`LedGiSampleStage.cs` の 472 行目と 484 行目で、`FindObjectsSortMode` と、それを引数に取る `FindObjectsByType` が非推奨になった、という内容です。6000.3 では出ていません
- `com.unity.pipeline` は 0.8.0-exp.1 から 1.0.1 に、URP は 17.3.0 から 17.7.0 に、manifest が自動で更新されました(`upgrade.diff`、`packages_resolved.txt`)
- そのほかの警告は、`com.unity.pipeline` パッケージ内の `SYSLIB0023` と `CompilationPipeline.GetAssemblies` の CS0618、レンダーパイプライン側の `Deprecated.cs` の注意です。元のコードの外にあります
- ビルドのログに `ArgumentException: Kernel 'Pattern' not found.` が出ます。4 構成のビルドすべてで 3 回ずつです。`-nographics` のエディタでビルドしたときのもので、プレイヤーでは出ていません(`checks.txt` の `shaders` と `player_log` が OK)

### 動画と raw の置き場

次はリポジトリに入れず、exia の `/Volumes/Disk4TB/Unity7URPBench/ledgi-ledgi-main-1/` に置いています。

- 比較動画: `compare_set-shadow-fog.mp4`、`compare_arena-mask-fog.mp4`、`compare_set-shadow.mp4`(左が 6000.3 Mono、右が 7000 CoreCLR。1920x540、60fps、約 20 秒)
- GIF: `compare_set-shadow-fog.gif` と `compare_set-shadow-fog_small.gif`
- `raw/`(各走行の CSV、スクリーンショット、`player.log`)

### まとめ

- 描画結果は、IL2CPP どうしでは全ケース一致しました。Mono / CoreCLR を含む組の差は、最大でも `mean_abs` 1.35e-5 です
- GPU 時間は、このケースの範囲では 6000.3 と 7000 で一方向の差は見えず、変わらないと考えています
- CPU メインスレッドは CoreCLR で Mono より 1 割前後短くなりました。ただし GPU 時間が長いため、フレームレートには表れていません
