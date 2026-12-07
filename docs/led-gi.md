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

- 6000.3 と 7000 で GPU 時間や見た目に差が出るかどうかは、まだ測っていません
- FrameTimingManager の GPU 時間が両版・両バックエンドで取れるかどうかも未確認です(取れないときは `gpu_valid_ratio` と `checks.txt` に出ます)

## 結果

(計測後に記入します)
