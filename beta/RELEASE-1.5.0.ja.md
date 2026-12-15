# RemoteToolFace v1.5.0 (beta)

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.0/beta/RELEASE-1.5.0.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.0/beta/RELEASE-1.5.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.0/beta/RELEASE-1.5.0.ja.md)

公開日: 2026-12-16 · 前版: [v1.4.0](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.4.0/beta/RELEASE-1.4.0.ja.md)

この版は、同じマシン上の 2 つのコントローラを区別する「自己申告名」（`--as`）と、四役の隔離試験（A が C を、B が D を操作）を追加しました。

## この版の変更点

- **コントローラの自己申告名 `--as`。** 同じホストの 2 つのコントローラはマシン名が同じなので、被操作側は同じ相手と見なしていました。`rtf call` / `rtf batch` が `--as 名前` を受け付け、被操作側はその名前で記録・照合します。同じホストのもう一方のコントローラは、インスタンス名とペアコードが正しくても NOT_PAIRED で拒否されます。`--as` を省略すると従来どおり（マシン名）です。
- **四役の隔離試験。** TESTING.md 第 5 節：A が C を、B が D を操作（A と B は同じ部屋、C と D は別の部屋）。A→C、B→D は基本 5 ツール（read / list / write / edit / exec）すべて成功。横流れは NOT_PAIRED、ペアコード違いは BAD_CODE、インスタンス名違いは AGENT_MISMATCH。
- **自己テスト 58 項目**（従来 55）：新しい第 13 群は、同じホストの 2 つのコントローラを `--as` で区別することを確認します。
- **v1.4.0 以降の同梱分**：1 つのスキルを複数の WB インスタンスで共有（インスタンス名簿、`rtf attach`、`--instance` ルーティング）、ウィンドウアプリが自前のサーバーを内蔵（`rtfui`）、実行時のエンドポイントは WB-AGENT インスタンス名ごとに命名（`face-<名前>.sock`）。

## アセット

| ファイル | SHA-256 |
|---|---|
| remotetoolface-1.5.0-macos-arm64.tar.gz | a920b50463683d1cde37e6695976f541948253fb08489ac47a72ed9d4bc2678b |
| remotetoolface-1.5.0-winx64.tar.gz | 0709568e84c644dd96de8fe4edfa488cf04c77b571d800cccadffdf8ffadd1fa |

どちらもフレームワーク依存です（.NET 10 ランタイムが必要）。展開後、`rtf ui` でウィンドウを開き、`rtf serve` で受信を開始します。
