# C# の書き方と GC の計測(Issue #2)

同じ処理を「従来の書き方」と「新しい書き方」で書き、割り当て量(GC の元)と速度を、Unity 6000.3(Mono / IL2CPP)と Unity 7000.0 アルファ(CoreCLR / IL2CPP)で比べます。

このページは測り方と読み方の説明です。**測っていない数値は書きません。** 「〜になる見込み」と書いてあるものは仮説で、計測の結果が出るまで事実として扱いません。

## 比べる 4 つの構成

| label | Unity | スクリプトの実行環境 |
|---|---|---|
| `u6000_3-mono` | 6000.3.28f1 | Mono |
| `u6000_3-il2cpp` | 6000.3.28f1 | IL2CPP |
| `u7000_0-coreclr` | 7000.0.0a23 | CoreCLR(.NET 10) |
| `u7000_0-il2cpp` | 7000.0.0a23 | IL2CPP(モジュールが入っていない間は測れません) |

- 7000.0 は**アルファ版**です。数値も挙動も、正式版では変わる可能性があります
- 6000.3 のコンパイルは C# 9 までです。新しい書き方は 7000 のプロジェクトにだけ入れ、`#if` を使わずに 6000.3 のコンパイルを通しています
- GC の設定(インクリメンタル GC など)は既定のまま変えず、`meta.json` に記録するだけにしています

## 書き方の 4 種類

- `legacy`: 従来の書き方。全構成で動く
- `legacy_interp`: S3 だけ。`$""` の補間。同じソースでも、6000.3 では `string.Format` に、7000 では補間ハンドラに変わる(コンパイラの差)
- `improved9`: C# 9 / netstandard2.1 で書ける改善。全構成で動く
- `modern`: C# 13〜14 / .NET 5〜10 の機能。7000 の 2 構成だけで動く

## 8 つのシナリオ

「1 回の処理」は規模 N を 1 回こなすことです。時間は **1 要素あたりの ns(処理 1 回の時間 ÷ N)** で比べます。

| ID | 規模 N | 従来の書き方(何が割り当てられるか) | 改善(機能と理由) | 6000.3 |
|---|---|---|---|---|
| S1 params | 10〜1M | `Sum4(params int[] xs)` を N 回呼ぶ。呼ぶたびに int[4] を割り当てる | modern: `params ReadOnlySpan<int>`(C# 13)。コンパイラがスタック上のインライン配列を渡す | legacy だけ |
| S2 LINQ | 10〜1M | `Where` / `Select` / `Sum`。クロージャ、デリゲート 2 つ、反復子 2 つ | improved9: `ReadOnlySpan<int>` の for ループ | 両方 |
| S3 文字列 | 10〜100k | `string.Format("{0},{1:F2};", …)`。int と float のボックス化、object[]、一時文字列 | legacy_interp: `$""`(7000 では中間の文字列ができない)。improved9: `TryFormat` で `stackalloc` した `Span<char>` に書く | legacy、legacy_interp、improved9 |
| S4 分解 | 10〜100k | `Split(',')` と `int.Parse(string)`。N 個の文字列と配列 | improved9: `IndexOf` で切り出し、`int.Parse(ReadOnlySpan<char>)`。modern: `MemoryExtensions.Split`(.NET 9) | legacy、improved9 |
| S5 ボックス化 | 10〜1M | struct を `IShape` 引数で渡す。呼ぶたびにボックス化 | improved9: `AreaOf<T>(T s) where T : struct, IShape` | 両方 |
| S6 一時コレクション | 10〜1M | `new List<int>()` に詰めて `ToArray()`。容量の倍増と配列のコピー | improved9: `ArrayPool<int>.Shared`。modern: List の使い回しと `CollectionsMarshal.AsSpan` | legacy、improved9 |
| S7 クロージャ | 10〜1M(問い合わせの数) | `Array.Exists(_data, x => x == target)`。毎回クロージャとデリゲートを割り当てる | improved9: `static` ラムダ + 状態の引数。modern: `AsSpan().Contains(target)` | legacy、improved9 |
| S8 lock | 10〜1M | `lock (object)`。割り当ては無く、時間だけ比べる | modern: `System.Threading.Lock`(C# 13 / .NET 9) | legacy だけ |

- 入力データは決まった値です。**同じシナリオと N では、どの書き方も同じ checksum を返します。** 一致しなければ `ok=0` になり、`checks.txt` に出ます

## 「書き方を変えなくても」の比較(仮説)

同じ `legacy` のソースを 4 構成で比べます。次はどれも**仮説で、まだ測っていません**。

- S1 / S5 / S7 の legacy: .NET 10 の JIT のエスケープ解析(小さな配列・ボックス・デリゲートをスタックに置く)で、CoreCLR では割り当てが減る可能性があります。設計時の 7000 エディタでの短い試行では減っていませんでした(プレイヤーでの挙動は未確認)
- S2 legacy: .NET 9〜10 での LINQ の内部改善
- S3 legacy_interp: 実行環境ではなくコンパイラの差です(C# 10 以降の補間ハンドラ)
- **IL2CPP には JIT が無い**ため、エスケープ解析の恩恵は無い見込みです。IL2CPP も測るのは、iOS / Android は IL2CPP で出すことになり、「書き方を直す価値」を示す比較になるからです

## 計測方法

### どこで測るか

**ビルドしたリリース(非開発)のプレイヤーで測ります。エディタでは測りません。** 理由は、`GarbageCollector.GCMode` がエディタでは使えないこと、エディタ自身の割り当てが混ざること、IL2CPP はプレイヤーにしか無いこと、出荷時の条件で測りたいことです。IL2CPP は Release の C++ 設定、マネージドのストリップは Minimal です。

### 割り当ての測り方(起動時に自己判定)

起動時に 1MB の配列を割り当てて、`GC.GetAllocatedBytesForCurrentThread()` の増え方を見ます。

- 1,000,000 以上増えれば `thread`(この API をそのまま使う)
- 増えなければ、`GarbageCollector.GCMode` を Disabled にできるかを試し、できれば `heapdelta`(GC を止めて `GC.GetTotalMemory` の差を取る)
- どちらも駄目なら `none`(alloc の列は -1)

どれを使ったかは `meta.json` の `alloc_method` と画面のヘッダに出ます。設計時の確認では、Unity の Mono(Boehm GC)の `GetAllocatedBytesForCurrentThread` は常に 0 でした(同梱の Mono のコマンドラインで確認。**プレイヤー本体では未確認**)。CoreCLR では正確に出ました。

**heapdelta の注意:** `heapdelta` は Boehm の粒度(4KB 程度)で切り上がった「ヒープの増え方」です。そのため**実行環境をまたいだ割り当ての比較は、桁(対数軸)で見てください。** 同じ実行環境の中の legacy と改善の比較は正確です。

### 1 セルの流れ

8 シナリオ × 2〜3 の書き方 × 5〜6 段階の規模を 1 セルずつ測ります。

1. `Setup(n)` のあと GC を回す
2. ウォームアップ(30 回以上かつ 0.1 秒以上、上限 1.0 秒)。そのあと 150ms 待つ(CoreCLR のバックグラウンドのティア 1 コンパイルを待つため)
3. 割り当ての測定。`K = min(2000, max(4, ceil(2,000,000 / N)))` 回の平均
4. 時間と GC 回数の測定。20 標本、1 セル最大 2.0 秒(超えたら `capped=1`)。ns/op は標本ごとに出し、median / min / max を取る。パーセンタイルは nearest-rank
5. `Teardown()`

### 走らせる順番

計測は 3 周です。順番は周ごとに回します(1 周目 A B C D、2 周目 B C D A、3 周目 C D A B。A=u6000_3-mono、B=u6000_3-il2cpp、C=u7000_0-coreclr、D=u7000_0-il2cpp)。撮影の走行は最後に A B C D で 1 回ずつです。確認用の短い走行(`-Quick`)は N = {100, 10000}、1 セル 0.5 秒まで、計測 1 周と撮影 1 回です。

## 画面と動画

- 画面は uGUI です。SafeAreaRoot の下に、割り当て量と 1 要素あたりの時間の折れ線グラフ(どちらも対数軸)を 2 枚置き、表を添えます
- CanvasScaler は 1920x1080 基準です。モバイル向けの規約は 1080x1920 ですが、この計測は横向きの PC で撮るため横基準にしています
- 画面での操作の UI は作っていません。計測 → シナリオごとの紹介とスクリーンショット → 終了、と自動で進みます
- **測定の間はフレームを返さない(同期で測る)ため、録画ではセルごとに 0.3〜3 秒ほど画面が止まって見えます。** 仕様です
- 撮影の走行(録画あり)の値は、計測の走行の値とは別物として扱い、集計(`aggregate.csv`)には入れません(`mode=measure` のみ)
- 灰色の線は、撮影の走行で u6000_3-mono の 1 周目の従来の書き方を重ねたものです

## 出力

| 物 | 場所 | リポジトリ |
|---|---|---|
| `cells_all.csv`、`aggregate.csv`、`diffstart*.csv`、`checks.txt`、`env.json`、`charts/**`、`sheets/*.jpg` | `results-cs/<runid>/` | 入れる |
| `raw/`(各回の CSV、スクリーンショット、player.log、capture.mp4)、`compare_2x2_present.mp4` | winpc → exia の `/Volumes/Disk4TB/Unity7URPBench/cs-<runid>/` | 入れない |

- `diffstart.csv`: 書き方ごとに、`time_from_n`(その N 以上のすべてで legacy / 改善 ≥ 1.10 になる最小の N)と `alloc_from_n`(legacy − 改善 ≥ 1024 B/op になる最小の N)。無ければ `none`
- `diffstart_cross.csv`: 各構成の legacy を u6000_3-mono の legacy と比べたもの(同じ定義)
- `cells.csv` の列は `tools/csbench/csvio.py` の `CELL_COLUMNS` が正本です

## 読むときの注意

- 数値は、このリポジトリの計測環境(winpc、RTX 4060 Ti)の 1 回分の結果です。別の PC や別の時刻では変わります
- アルファ版の結果は、正式版の挙動を保証しません
- 仮説と実測を混ぜません。結果を書く記事・動画では、`aggregate.csv` の値を引いて書きます

## 再計測の手順

README の「C# の書き方の計測(#2)」を参照してください。
