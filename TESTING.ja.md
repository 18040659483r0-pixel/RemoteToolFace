# RemoteToolFace — テストの方法

[English](TESTING.md) · [中文](TESTING.zh-CN.md) · [日本語](TESTING.ja.md)

> 2 層: 単体自測（メモリ内で実行）と分離実測（実 TCP + 実 rtf + 複数インスタンス）。

## 1. 単体自測（ネットワーク不要、実状態を触らない）

```bash
cd software-company/e_skill/RemoteToolFace
dotnet run --project SelfTest/SelfTest.csproj -c Release
```

判定: 末尾が --- PASS 70 · FAIL 0 ---

範囲: ペアリングと状態機械、2 つのゲート（身元 / 認可）、封筒の往復、インスタンス身元（WB-AGENT 名 + ペアリングコード）、1 対多（相手名簿・相手ごとの認可・相手ごとの統計）、runtime の失敗応答をそのまま持ち帰る、エンドポイントが無いときは正直にエラー、新版 WB のエンドポイント位置（インスタンス名から `state/remote-tool/face-<名前>.sock` を探す・インスタンス名の安全化・トークンパスの導出）、署名身元、セッション暗号化。

## 2. 分離実測: A が B / C / D を制御（5 つの基本ツール）

単体自測はメモリ内の偽クライアントを動かすが、分離実測は実 TCP + 本物の rtf コマンドライン + 実ソケットのエンドポイントを動かす。

分離の 3 点セット（3 台が互いに干渉しないように）:

| 項目 | 環境変数 | 役割 |
|---|---|---|
| 1 マシン 1 エンドポイントディレクトリ | RTF_FACE_DIR=あるディレクトリ（または替身が `<設定ディレクトリ>/state/remote-tool/face-<名前>.sock` を作る） | それぞれの `face-<インスタンス名>.sock` と `.token` が混ざらない（新版 WB の規定。HOME はもうエンドポイントの位置を決めない） |
| 1 マシン 1 状態ファイル | RTF_GATE_FILE=あるディレクトリ/gate.xml | それぞれのペアリング / ゲート / 統計 |
| 1 マシン 1 ポート | --port 19641/19642/19643 | それぞれ待ち受ける |

手順:

1. 「制御モードが開いた」runtime エンドポイントを 3 台起動 — 第 3 節参照
2. 各台でサービスを起動: RTF_GATE_FILE=... RTF_FACE_DIR=... rtf.sh serve --no-ui --bind 127.0.0.1 --port 1964x
3. 各台でペアリングしてゲートを開く: rtf pair → rtf accept 相手 コード → rtf open --tools read,list,write,edit,exec
4. 制御端 A が各台の 5 つの基本ツールを順に呼ぶ:
   - rtf call 127.0.0.1:1964x read path ファイル
   - rtf call 127.0.0.1:1964x list path ディレクトリ
   - rtf call 127.0.0.1:1964x write path ファイル content テキスト
   - rtf call 127.0.0.1:1964x edit path ファイル oldText 旧 newText 新
   - rtf call 127.0.0.1:1964x exec command "echo ok; uname -s" --shell raw

判定: 3 台 × 5 ツールすべて成功。書き込んだファイルがディスクに残り、edit の変更が効く。未許可のツールは拒否（`TOOL_NOT_GRANTED`）、ゲート閉は拒否（`GATE_CLOSED`）、誤ったインスタンス名は拒否（`AGENT_MISMATCH`）。

## 3. 替身 runtime エンドポイント（なぜ、何をするか）

なぜ本物の runtime を直接使わないか: 制御モードの唯一の入口 remote_control_mode はローカルのモデルを止める — セッションを実行中のプロセスは自分をテストできない。そこで分離では「同じメッセージ形状の替身エンドポイント」を「制御モードが開いた」runtime の代わりに使う。rtf クライアント → 分派 → RemoteFaceClient → エンドポイントの経路はすべて本物。

替身がそっくり作らなければならない 3 つ:

1. パス: 新版 WB 規定 = `<インスタンス設定ディレクトリ>/state/remote-tool/face-<インスタンス名>.sock`（Unix ドメインソケット）と同じ名前の `.token`（ランダムなトークン。ファイルの中身がそのままトークン）。制御モードが開いているときだけ存在する。旧版/予備 = `~/.agentruntime/remote-tool/face.sock`。テストでは `RTF_FACE_DIR` でエンドポイントのディレクトリを指定できる。
2. フレーム: 4 バイトのリトルエンディアン長 + UTF-8 XML（一問一答、1 接続 1 要求）
3. メッセージ:
   - 要求: request version="1" id source time token、中に call（name + 引数）
   - 応答: response version="1" id ok time、中に tool / source / arrivedAt / truncated / output。失敗時は error code も

トークン検証: 要求の token 属性が face.token の中身と等しくないと BAD_TOKEN を返す。

替身は 5 つの基本ツールだけを実装すればよい: read（ファイルを読む）、list（ディレクトリを列挙）、write（ファイルを書く）、edit（テキストを置換）、exec（/bin/sh -c でコマンドを走らせ、出力 + exit=N）。

## 5. 4 役の分離実測: A が C を、B が D を制御（A/B は同じマシン、C/D は同じマシン）

なぜ別に測るか: 2 つの制御端が同じマシンにいるとマシン名が同じになる。区別しないと、制御される側は A と B を同じ人とみなす — どちらかがペアリングすれば、もう片方も使える。

分離の方法:

- C、D（制御される側）: それぞれ独立したエンドポイントディレクトリ（各自 `face-<インスタンス名>.sock` と `.token`）、それぞれの RTF_GATE_FILE、それぞれのポート 19661 / 19662;
- A、B（制御端）: それぞれの RTF_GATE_FILE / RTF_PEERS_FILE。呼び出し時に `--as wb-a` / `--as wb-b` で自己申告。

手順:

1. 制御される側 C、D の替身エンドポイントを起動（それぞれ独立した設定ディレクトリ: `<設定ディレクトリ>/state/remote-tool/face-<インスタンス名>.sock`、新版 WB のパス）— 第 3 節参照。2 つの替身は同じビルド済み dll を使うこと（`dotnet run` で都度ビルドすると 2 つがビルドキャッシュで衝突する）
2. C、D それぞれで制御される側を起動: rtf serve --no-ui --port 19661 --agent wb-c --code 333333（D は 19662 / wb-d / 444444）
3. ペアリング: rtf call 127.0.0.1:19661 pair コード --as wb-a --agent wb-c --code 333333。B と D も同様に `--as wb-b`
4. 各々のゲートを開く: rtf open --tools read,list,write,edit,exec --peer wb-a（D は `--peer wb-b`）
5. A が C の 5 つの基本ツールを順に呼ぶ（`--as wb-a --agent wb-c --code 333333` を付ける）。B は D を呼ぶ

判定（2026-12-16 の実測で全通過）:

- A→C の 5 ツール（read / list / write / edit / exec）がすべて rc=0。B→D も同様に 5 つとも rc=0
- B→C、A→D はどちらも拒否: NOT_PAIRED（終了コード 11）
- 誤ったペアリングコードは BAD_CODE（終了コード 20）· 誤ったインスタンス名は AGENT_MISMATCH（終了コード 19）
- 制御端が `--as` なし（マシン名に戻る）→ NOT_PAIRED。名前が確かに分かれている証拠
- C の名簿は wb-a だけ、D の名簿は wb-b だけ。統計も各自の 5 回成功だけを記録
- 後片付け: 2 つのポートを解放、替身プロセスを停止、一時ディレクトリはゴミ箱へ

## 4. よくある問題

| 症状 | 原因 | 対処 |
|---|---|---|
| `FACE_UNAVAILABLE` | エンドポイント `face-<名前>.sock` / `.token` が無い | まず WB をインスタンス名つきで制御モードへ: `remote_control_mode{state:on,instance:<名前>}`（新版エンドポイントは制御モードのときだけできる）。そのあと `rtf attach <名前> [インスタンス設定ディレクトリ]` |
| `GATE_CLOSED` | このマシンで制御モードが開いていない | 本物の runtime は remote_control_mode state=on が必要。替身エンドポイントは開いている扱い |
| `TOOL_NOT_GRANTED` | この相手にこのツールが許可されていない | rtf open --tools ... [--peer 相手] |
| `NOT_PAIRED` | この相手が名簿にない | rtf accept 相手 コード |
| `AGENT_MISMATCH` / `BAD_CODE` | インスタンス名またはペアリングコードの不一致 | rtf serve --agent X --code N を確認 |
| `LOCAL_TURN_ACTIVE` | ローカルのモデルがまだ今回のターンを終えていない | ターンが終わってから呼び直す |
