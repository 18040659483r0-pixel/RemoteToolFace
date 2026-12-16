# RemoteToolFace v1.5.1 (beta)

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.1/beta/RELEASE-1.5.1.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.1/beta/RELEASE-1.5.1.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.1/beta/RELEASE-1.5.1.ja.md)

公開日: 2026-12-16 · 前版: [v1.5.0](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.0/beta/RELEASE-1.5.0.ja.md)

新しい WhiteBox（v1.3.3.00+）のエンドポイント方式に合わせました。エンドポイントは事前に作られず、HOME にも固定されません。制御モードに入った瞬間に、インスタンス名つきでそのインスタンス自身の state ディレクトリに作られます。

## この版の変更点

- **エンドポイントの位置が変わりました。** WhiteBox v1.3.3.00+ は `remote_control_mode{state:on,instance:<名前>}` に入った時点で `<インスタンス設定ディレクトリ>/state/remote-tool/face-<インスタンス名>.sock`（同名の `.token` / `.xml` / `.audit.log`）を作ります。制御モードを抜けると停止し、ファイルも削除されます。起動引数 `--instance` と環境変数 `WB_INSTANCE` は廃止されました。
- **`rtf attach <インスタンス名> [設定ディレクトリ]`** が新しい規則でエンドポイントを探します（新設の `LocalEndpointLocator`）。既定クライアントは HOME パスを固定しなくなりました。旧 `~/.agentruntime/remote-tool` はフォールバックのみです。
- **ドキュメント更新。** SKILL.md と TESTING.md から「インスタンスごとに HOME を分ける」という旧い説明を削除しました（Windows では元々分けられません）。
- **セルフチェック 64 項目**（旧 58 項目）：第 14 群を追加 —— インスタンス名による検索、名前の安全化、トークンパスの導出。
- **二環境・四役の隔離試験**：A と B が同じコントローラ環境、C と D が同じ被制御環境。A→C、B→D は五つのツール（read / list / write / edit / exec）がすべて成功。横槍は `NOT_PAIRED`、誤ったペアリングコードは `BAD_CODE`、誤ったインスタンス名は `AGENT_MISMATCH`、`--as` なしも `NOT_PAIRED`。

## アセット

| ファイル | SHA-256 |
|---|---|
| remotetoolface-1.5.1-macos-arm64.tar.gz | aff4ca3f15cbc919f4b4812029d2416ef5dd82527abb6365f06010f9778c16e5 |
| remotetoolface-1.5.1-winx64.tar.gz | d9646e1b0b96fc4d37c13a45550e0cc8509cea5a6edb21820c85d407c64261ad |

どちらもフレームワーク依存です（.NET 10 ランタイムが必要）。展開後、`rtf ui` でウィンドウを開き、`rtf serve` で受信を開始します。
