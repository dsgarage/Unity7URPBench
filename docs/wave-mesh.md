# 波打つ Mesh で C# の書き方とランタイムの違いを目で見る(Issue #5)

9 万頂点の格子を C# で毎フレーム波打たせ、「従来の書き方」と「C# 9 で書ける改善」の違い、および Unity 6000.3(Mono / IL2CPP)と 7000.0 アルファ(CoreCLR / IL2CPP)の違いを、フレーム時間のグラフと GC のランプで見せるデモです。#2 の `CsBench` に `Runtime/Wave/` を足した別のシーン・別の exe(`Builds\wave-<label>\WaveMesh.exe`)で、#2 の既存ファイルは変えていません。

このページは仕様と読み方の説明です。**測っていない数値は書きません。** 「〜の可能性がある」と書いてあるものは仮説で、計測の結果が出るまで事実として扱いません。

## 比べる構成

| label | Unity | スクリプトの実行環境 | 描画 |
|---|---|---|---|
| `u6000_3-mono` | 6000.3.28f1 | Mono | ビルトイン RP |
| `u6000_3-il2cpp` | 6000.3.28f1 | IL2CPP | ビルトイン RP |
| `u7000_0-coreclr` | 7000.0.0a23 | CoreCLR(.NET 10) | URP |
| `u7000_0-il2cpp` | 7000.0.0a23 | IL2CPP(モジュールが入っていない間は測れません) | URP |
| `u6000_3-mono-noinc`(任意) | 6000.3.28f1 | Mono、インクリメンタル GC を切る | ビルトイン RP |
| `u6000_3-il2cpp-noinc`(任意) | 6000.3.28f1 | IL2CPP、インクリメンタル GC を切る | ビルトイン RP |

- 7000.0 は**アルファ版**です。数値も挙動も、正式版では変わる可能性があります
- 6000.3 はビルトイン RP、7000 は URP です。そのため `frame_ms` のうち描画の部分は構成どうしで比べません。比べるのは C# の部分(`script_ms`)と GC の起き方です
- `noinc` の 2 構成は既定の計画に入れていません(必要なときに `wave_run.ps1 -Only` で指定します)

## 画面の仕様

- 格子は 300 x 300 頂点(90,000 頂点、三角形は 299 x 299 x 2)で、一辺は 20 ユニット、原点が中心です。`indexFormat` は UInt32、`MarkDynamic()` を使います
- 波の高さは、両方の書き方が同じ関数を呼びます

```csharp
public static float Height(float x, float z, float r, float t)
{
    return 0.45f * (float)Math.Sin(1.1f * r - 2.2f * t)
         + 0.25f * (float)Math.Sin(0.7f * x + 0.5f * z + 1.3f * t);
}
```

- `t` は起動時に始めた Stopwatch の経過秒です。実時間で動くので、止まったフレームでは波が飛んで見えます
- 法線の計算(`RecalculateNormals`)は C# から外してあります。シェーダー `Dsgarage/WaveHeight` が画面上の微分から求めるので、光源は置きません。こうすると C# の差だけが残り、ビルトイン RP と URP で見た目がそろいます
- 画面(uGUI、基準 1920x1080): 見出し、書き方の札、3D 表示、一定速度の目印(止まると残像の間が空きます)、右の数値パネル、フレーム時間のグラフ。UI はすべて `SafeAreaRoot` の子です。3D 表示の外側の背景だけ、SafeArea の外の兄弟要素にしています
- 右の数値パネル: FPS(直近 0.5 秒の平均)、フレーム時間(直近 600 フレームの最大)、C# の処理(Mesh の更新。読む / 計算 / 書く)、1 フレームの割り当て(Mesh の更新)、GC 回数/分(RUN の開始から)と GC ランプ、`mesh.vertices` の挙動(プローブの結果)
- グラフ: 直近 600 フレームの棒。灰青がフレーム時間、青が C# の処理、赤が GC の起きたフレームです

## 2 つの書き方

`legacy`(従来): 読むたびに新しい配列(約 1MB)が来ます。

```csharp
Vector3[] v = _mesh.vertices;                 // 呼ぶたびに新しい配列
for (int i = 0; i < v.Length; i++) v[i].y = WaveMath.Height(_g.X[i], _g.Z[i], _g.R[i], t);
_mesh.vertices = v;
```

`improved9`(C# 9 で書ける改善): 配列を使い回し、`Span<Vector3>` で計算して `SetVertices(Vector3[])` を呼びます。

```csharp
Span<Vector3> v = _buf;                       // 配列を使い回す
for (int i = 0; i < v.Length; i++) v[i].y = WaveMath.Height(_g.X[i], _g.Z[i], _g.R[i], t);
_mesh.SetVertices(_buf);                      // 既定のフラグ(境界の再計算あり。setter と同じ条件)
```

- どちらも全構成で動きます
- 7000 だけの書き方(modern)は採っていません。`SetVertices` の Span 版は 6000.3 と 7000.0.0a23 のどちらにも無く、C# の新しい言語機能で割り当てがさらに減る余地が無いためです

## 1 回の走行の流れ

1 プロセスが「1 構成 x 1 書き方」を受け持ちます。

1. BOOT(約 3 秒): 引数を読み、割り当ての測り方を決め、格子・Mesh・HUD を作り、プローブを行います
2. WARM(`-wv-warm` 秒、既定 5): 本番と同じ処理を回して記録します(phase=warm)。集計には使いません
3. RUN(`-wv-sec` 秒、既定 60): phase=run。集計の対象です
4. END(3 秒): 波は動かし続けます(phase=end)。1 秒後にスクリーンショット(`shot.png`)、3 秒後に `frames.csv`・`meta.json`(確定版)・`done.flag` を書いて終了します

フレームごとの記録は、あらかじめ確保した配列(20 万フレーム分)にためて、END で一括して CSV に書きます。RUN の間は割り当てを起こさないようにしています(HUD の数字は起動時に作った文字列を差し替えるだけです)。

## 区間の定義と、各列の意味

Update の先頭で時刻を取り、**前回の Update 先頭から今回の Update 先頭まで**を 1 行にします。

- `frame_ms`: その区間の長さ
- `gc0_delta` / `gc1_delta` / `gc2_delta`: その区間に起きた GC の回数
- `script_ms` / `get_ms` / `calc_ms` / `set_ms` / `hud_ms` / `alloc_script_est`: **前回の Update で測った値**(同じ区間に属します)
- `script_ms` は **Mesh の更新だけ**(読む + 計算 + 書く)です。HUD の更新は `hud_ms` に分けています
- `frame_ms − script_ms − hud_ms` は描画と垂直同期の待ちで、C# とは関係ない部分です
- `alloc_frame_bytes`: 割り当ての測り方が `thread` のときだけ、区間の割り当て量です。それ以外は -1
- `alloc_script_est`: Mesh の更新の割り当て量です。測り方が `thread` なら実測、`heapdelta` ならヒープの増分からの**推定**です(前後で GC が起きたときは -1)

### 割り当ての測り方

#2 と同じ `CsMeasure.Calibrate()` で決めます。

- `thread`: `GC.GetAllocatedBytesForCurrentThread` の差
- `heapdelta`: `GC.GetTotalMemory(false)` の差(推定)
- `none`: 測れない(-1)

`heapdelta` の構成では、`alloc_script_est` は推定です。**正確な値は `meta.json` のプローブ(GC を止めて測った値)を見てください。**

### プローブ

`meta.json` に次を残します。`mesh.vertices` を 2 回読んだ配列が同じ参照か(`getter_new_array`)、1 回読んだときの割り当て(`getter_alloc_bytes`)、各書き方の Tick 1 回の割り当て(`probe_alloc_legacy`、`probe_alloc_improved9`)、各書き方で計算した後の頂点の y の合計(`probe_sum_y_legacy`、`probe_sum_y_improved9`。同じ関数を使うので一致するはずで、一致しなければ `checks.txt` で NG になります)。

## 撮影の走行

撮影の走行(mode=capture)は計測の走行(mode=measure)とは別で、録画の負荷を含みます。フレーム時間の比較には measure の走行だけを使います。録画は ffmpeg の `ddagrab`(Desktop Duplication)と `h264_nvenc` で 60fps が既定です。映像が黒い、または fps が足りないときは、`wave_common.ps1` の `$WaveCaptureMode` を `rect`(gdigrab)に変えます。

## インクリメンタル GC

- 6000.3 の Boehm GC は、既定でインクリメンタル GC が有効です。垂直同期で余った時間に GC が分けて行われ、とげが目立たない**可能性があります**(まだ測っていません)
- 確かめるために、インクリメンタル GC を切った構成(`noinc`)をビルドできます。ビルドの入口に `-csGcIncremental 0` を渡し、ビルドの後は設定を元に戻します(#2 のビルドに持ち越さないため)
- 既定の計画には入れていません。入れるかどうかは、Quick 走行で `u6000_3-mono` と並べてから決めます

## 垂直同期

既定は垂直同期あり(`-wv-vsync 1`。60fps に抑えられる)です。この設定では、Mono と CoreCLR の C# の速さの差は FPS に出ず、`script_ms` の数値だけに出ます。FPS でも差を見せたいときは、`wave_run.ps1 -Vsync 0` で垂直同期を切った run を別に作ります(`-RunId <id>-novsync -Vsync 0 -Rounds 1`)。垂直同期の値は `meta.json` の `vsync` で区別できるので、集計の側では変更は要りません。

## 常駐データ

何のためか: 従来の書き方は毎フレーム約 1MB を割り当てますが、デモのヒープはほぼ空なので、GC 1 回が軽く、カクつきが見えにくくなります。実際のゲームのように、生きたオブジェクトを数百 MB 常駐させて、GC 1 回の重さを現実に近づけるためのオプションです。

作り方: `-wv-resident-mb <MB>`(既定 0 = 作らない)。BOOT で、記録用の配列を確保する前に `WaveResident.Build` が `ResidentNode`(参照 2 個、Vector3、float、int、`int[4]`)を作ります。1 ノードは `ResidentNode` と `int[4]` の 2 オブジェクトで、目安 100 B として `MB × 1024 × 1024 / 100` 個を、長さ 1,000 の連結リスト(`Next`)に分けて保持します。各ノードの `Child` は同じリスト内の 7 個先を指し、GC が参照をたどる量を増やします。値は決まった式で入れ、乱数は使いません。作成の前後に GC を回し、`GC.GetTotalMemory(true)` の差を実測値として meta.json の `resident_bytes_measured` に、オブジェクト数を `resident_objects` に残します。

注意: 数百 MB という大きさと 100 B/ノードは仮定です。実際のゲームのヒープを測った値ではありません。画面の見出しに「常駐データ: <MB> MB(オブジェクト <n> 個)」を出します(0 のときは「常駐データ: なし」)。`wave_run.ps1 -ResidentMb <MB>` で全項目に渡せ、`-NoCapture` で撮影の走行を省けます。集計では `wave_runs.csv` と `wave_aggregate.csv` に `resident_mb` と `vsync` の列が付きます。

## 仮説と実測の区別

- 90,000 頂点の `Vector3[]`(約 1,080,000 B)は、CoreCLR では 85,000 B を超えるので LOH に置かれ、第 2 世代の GC を誘う**可能性があります**。まだ測っていません。そのため `gc2_delta` も記録します
- プローブの値が期待と違っても、直さずにそのまま報告します

## 出力

`results-wave\<runid>\raw\<label>\<variant>\<mode>_r<k>\` に、`frames.csv`、`events.csv`、`meta.json`、`player.log`、`shot.png`、`done.flag`(撮影の走行ではさらに `capture.mp4`、`capture_start.txt`)を置きます。走行が途中で止まった跡は、`<mode>_r<k>_incomplete_<日時>` という名前に退避されます(集計の対象外です)。

リポジトリには `results-wave/<id>/` の小さい物(`wave_runs.csv`、`wave_aggregate.csv`、`checks.txt`、`env.json`、`charts/`、`sheets/`)だけを入れ、`raw/` と動画は exia の `/Volumes/Disk4TB/Unity7URPBench/wave-<id>/` に置きます。
