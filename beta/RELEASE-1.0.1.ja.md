# RemoteToolFace v1.0.1（beta）

[English](RELEASE-1.0.1.md) · [中文](RELEASE-1.0.1.zh-CN.md)

> ⬇️ **ソースとインストーラ：英語リリースページ下部の Assets** → https://github.com/18040659483r0-pixel/RemoteToolFace/releases/tag/v1.0.1
> このページは説明のみです。開けない場合は末尾の直リンクをご利用ください。

> **beta** — API とエラーコードは変更される可能性があります。

あるマシンのツール面を、認可された相手に開放します。ペアリング、ツール単位の認可、そして**実行権はあるべき場所に残す**設計です。

## 三つのゲートを意図的に分離

| ゲート | 判定する側 | 何を答えるか |
|---|---|---|
| アイデンティティ | 本コンポーネント | ペアリング済みの相手か？ |
| ツール認可 | 本コンポーネント | この相手はこのツール名を使えるか？ |
| 実行範囲 | ローカル runtime | このパス / コマンドに触れてよいか？ |

**実行範囲をここで判定しない理由**：実行者だけが自分の境界を知っています。同じルールを二か所で判定すれば、いずれ食い違います。そして食い違った瞬間、ルールは実質的に存在しなくなります。

## 必要なもの

**.NET 10 ランタイム**（SDK ではありません）：<https://dotnet.microsoft.com/download>

さらに、リモートツール面を有効にした WhiteBox runtime が必要です。本コンポーネントは自分では何も実行しません。

## 実行方法

```bash
tar -xzf remotetoolface-1.0.1-macos-arm64.tar.gz -C rtf

# 制御される側
./rtf/rtf.sh pair --ttl 30              # 6桁のコードを表示
./rtf/rtf.sh open --tools read,list,exec
./rtf/rtf.sh serve --bind <LAN内IP> --port 8787

# 制御する側
./rtf/rtf.sh call <相手IP>:8787 pair <コード>
./rtf/rtf.sh call <相手IP>:8787 read path /etc/hosts
```

Windows では `rtf\rtf.cmd`、引数は同じです。

**起動スクリプトを使ってください。`rtf` / `rtf.exe` を直接実行しないでください** — 理由は同上：直接実行すると .NET のシステム既定位置しか見ません。

バージョン確認：`./rtf/rtf.sh --version` → `rtf 1.0.1`

## 1.0.0 からの変更

最初の公開リリースです。

## 既知の制限（正直なリスト）

- **ローカルの WhiteBox runtime が必要**：本コンポーネントは伝令であり、実行者ではありません。
- **トランスポートは暗号化されていません**：ペアリング、認可、その後どこまで露出するかは自分で決めてください。
- **制御中は被制御側のローカルモデルが停止します**：そのキーボードの前にいる人だけが終了できます。
- **ペアリングコードには有効期限があります**：既定 15 分、`--ttl` で 1〜60 分に調整可能。ペアリング成功で即座に無効になります — 接続の持続時間とは無関係です。

## 直接ダウンロード

- macOS（Apple Silicon）：https://github.com/18040659483r0-pixel/RemoteToolFace/releases/download/v1.0.1/remotetoolface-1.0.1-macos-arm64.tar.gz
- Windows x64：https://github.com/18040659483r0-pixel/RemoteToolFace/releases/download/v1.0.1/remotetoolface-1.0.1-winx64.tar.gz
- macOS チェックサム：https://github.com/18040659483r0-pixel/RemoteToolFace/releases/download/v1.0.1/remotetoolface-1.0.1-macos-arm64.tar.gz.sha256
- Windows チェックサム：https://github.com/18040659483r0-pixel/RemoteToolFace/releases/download/v1.0.1/remotetoolface-1.0.1-winx64.tar.gz.sha256

リリースページ：https://github.com/18040659483r0-pixel/RemoteToolFace/releases/tag/v1.0.1

## ライセンス

MIT — [LICENSE](../LICENSE) を参照してください。