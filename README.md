# Unity7URPBench

Unity 6000.3(Mono / IL2CPP)と Unity 7000.0 アルファ(CoreCLR / IL2CPP)で、同じ合成シーンの URP の負荷を計測して比べるデモです。

- 計測環境: Windows スタンドアロンビルド(winpc、RTX 4060 Ti)
- ブランチ運用: Git Flow(`main` / `develop` / `feature/<issue>-<slug>`)。`main`・`develop` へは PR 経由のみ

## C# の書き方の計測(#2)

従来の書き方と新しい書き方(C# 9 で書ける改善、C# 13〜14 / .NET 9〜10 の機能)で、割り当て量と速度を比べるデモです。測り方と読み方は [docs/csharp-bench.md](docs/csharp-bench.md) にあります。

### 構成

- `CsBench/`、`CsBenchModern/`、`Projects/CsU6000_3`、`Projects/CsU7000_0`: C# 側(計測の本体、画面、ビルド)
- `tools/csbench/`: 集計・グラフ・並べ画像・動画の Python
- `tools/winpc/cs_*.ps1`: winpc での同期・ビルド・実行・後処理(作業コピーは `C:\Users\dsgar\U7C`。#1 の `U7B` とは別)
- `results-cs/<runid>/`: 結果(小さい物だけ。大きい物は exia の `/Volumes/Disk4TB/Unity7URPBench/cs-<runid>/`)

### 必要なもの

- winpc の Unity 6000.3.28f1 と 7000.0.0a23(7000 の IL2CPP はモジュールが入るまで飛ばされます)
- 後処理は `C:\Users\dsgar\U7B\.venv`(matplotlib 入り)を使うだけで、変更しません
- 計測中は winpc にログインしたまま、ロックしない・画面をスリープさせない・ほかの窓を前に出さない

### 再計測の手順

`<id>` は計測ごとに変える名前です(例: `cs-20261202-1`)。Mac から ssh で実行します。`...` は `ssh winpc 'powershell -NoProfile -ExecutionPolicy Bypass -File C:\Users\dsgar\U7C\tools\winpc\` の略です(`cs_*.ps1 引数` の後ろを `'` で閉じます)。

1. 変更を push する(`feature/2-csharp-gc-bench` など)
2. 同期: `...cs_sync.ps1 -Ref <branch>'`
   - 初回は作業コピーがまだ無いので、`cs_sync.ps1` を scp で winpc に送り、そのファイルを `-File` で実行します(clone されます)
3. ビルド: `...cs_build.ps1 -Label all'`(1 本だけなら `-Label u7000_0-coreclr` など)
4. 走行: `...cs_run.ps1 -RunId <id>'`(確認だけなら `-Quick`、構成を絞るなら `-Only u6000_3-mono,u7000_0-coreclr`)
5. 進み具合: `...cs_status.ps1 -RunId <id>'`(`ALL_DONE=True` になるまで繰り返す)
6. 後処理: `...cs_post.ps1 -RunId <id>'`
7. 取り込み: 小さい物(`cells_all.csv`、`aggregate.csv`、`diffstart*.csv`、`checks.txt`、`env.json`、`charts`、`sheets`)を `scp` で `results-cs/<id>/` に取り、大きい物(`raw/`、MP4)は exia の `/Volumes/Disk4TB/Unity7URPBench/cs-<id>/` に置く

## 波打つ Mesh(#5)

9 万頂点の Mesh を C# で毎フレーム波打たせ、従来の書き方と C# 9 の改善、および Mono / IL2CPP / CoreCLR の違いを、フレーム時間のグラフと GC のランプで見せるデモです。仕様と読み方は [docs/wave-mesh.md](docs/wave-mesh.md) にあります。

- `CsBench/Runtime/Wave/`、`CsBench/Editor/WaveBuild.cs`: C# 側(#2 の `CsBench` に足したもの。#2 のファイルは変えていません)
- `tools/winpc/wave_*.ps1`: winpc での同期・ビルド・実行・後処理(作業コピーは #2 と同じ `C:\Users\dsgar\U7C`)
- `results-wave/<runid>/`: 結果(小さい物だけ。大きい物は exia の `/Volumes/Disk4TB/Unity7URPBench/wave-<runid>/`)

手順(`...` は `ssh winpc 'powershell -NoProfile -ExecutionPolicy Bypass -File C:\Users\dsgar\U7C\tools\winpc\` の略):

1. 変更を push する
2. 同期: `...cs_sync.ps1 -Ref <branch>'`
3. ビルド: `...wave_build.ps1 -Label all'`(1 本だけなら `-Label u7000_0-coreclr` など。インクリメンタル GC を切った `u6000_3-mono-noinc` / `u6000_3-il2cpp-noinc` は個別指定だけ)
4. 走行: `...wave_run.ps1 -RunId <id>'`(確認だけなら `-Quick`、構成を絞るなら `-Only u6000_3-mono`、垂直同期を切るなら `-Vsync 0`)
5. 進み具合: `...wave_status.ps1 -RunId <id>'`(`ALL_DONE=True` になるまで繰り返す)
6. 後処理: `...wave_post.ps1 -RunId <id>'`
7. 取り込み: 小さい物を `scp` で `results-wave/<id>/` に取り、大きい物(`raw/`、MP4、GIF)は exia に置く

- 走行が途中で止まったときは `...wave_run.ps1 -RunId <id> -Resume'`。終わった項目は飛ばし、途中の項目は `_incomplete_` に退避してやり直します。winpc を再起動したあとは、ユーザーがログインしてから実行します
- 計測中は winpc にログインしたまま、ロックしない・画面をスリープさせない・ほかの窓を前に出さない
