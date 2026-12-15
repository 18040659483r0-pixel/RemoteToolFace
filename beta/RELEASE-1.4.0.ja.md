# RemoteToolFace v1.4.0 (beta)

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.4.0/beta/RELEASE-1.4.0.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.4.0/beta/RELEASE-1.4.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.4.0/beta/RELEASE-1.4.0.ja.md)

公開日: 2026-12-16 · 前版: [v1.1.1](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.1.1/beta/RELEASE-1.1.1.md)

この版はマルチインスタンス識別、一対多のペア相手、ペア相手ごとの統計、TESTING.md を追加しました。

## この版の変更点

- **マルチインスタンス識別。** エンベロープに `Agent` / `Code` を追加。名前不一致は AGENT_MISMATCH（終了コード 19）、コード不一致は BAD_CODE（終了コード 20）。
- **一対多。** ゲートはペア相手の名簿を保持し、複数の相手と同時にペアになれます。各相手は独自の権限と開閉状態を持ちます。`rtf open / close / revoke` は `--peer 名前` に対応（省略時は全部）。
- **相手ごとの統計。** 各ペア相手が成功回数・直近のツール・成否を記録します。
- **TESTING.md。** テスト方法を記載。

## アセット

| ファイル | SHA-256 |
|---|---|
| remotetoolface-1.4.0-macos-arm64.tar.gz | 545390d9a88e60277277258aa1fc39aa7bee7d2fb5fdb2f3379492bbda85e065 |
| remotetoolface-1.4.0-winx64.tar.gz | 71eba3d9c5e3471c1fef8ea885f75a014839a2d7b0590923e188c6ab91ac8b1b |

両パッケージはフレームワーク依存（.NET 10 ランタイムが必要）。
