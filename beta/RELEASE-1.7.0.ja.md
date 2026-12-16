# RemoteToolFace v1.7.0（beta）

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.7.0/beta/RELEASE-1.7.0.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.7.0/beta/RELEASE-1.7.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.7.0/beta/RELEASE-1.7.0.ja.md)

公開日：2026-12-17 · 前回：[v1.5.1](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.1/beta/RELEASE-1.5.1.md)

相手の identity を「マシン名」から**長期鍵**に変え（v1.6.0）、セッション経路を**暗号化**しました（v1.7.0）。

## 変更点

- **鍵で相手を識別（v1.6.0）**：これまでは相手が名乗るマシン名で識別していました。ネットワークを変えると macOS がホスト名を `…-2` に変え、相手は他人になりました（`NOT_PAIRED`）。現在は各端が長期的な RSA 鍵（`signing.key`、権限 600、状態ファイルと同じディレクトリ。`RTF_SIGNING_KEY` で変更可）を持ち、identity は `keyid` = 公開鍵 PEM の SHA-256 先頭 16 桁。ペアリングで公開鍵を渡し、各リクエストには署名・タイムスタンプ（±120 秒）・ナンス（リプレイ拒否）が付きます。マシン名と IP はラベルのみ。
- **セッション暗号化（v1.7.0）**：ハンドシェイク `ENC1HELLO` / `ENC1WELCOME` は一時 ECDH P-256 鍵を持ち、長期鍵で署名されます（中間者対策）。導出したセッション鍵で各フレームを AES-256-GCM で暗号化し、単調増加するシーケンス番号を付けます（リプレイ拒否）。一時鍵はハンドシェイク後に破棄。サーバは旧版の平文クライアントも受け付けます。クライアントは常に暗号化を試み、相手が非対応なら `E2E_PROTOCOL` を返します。
- **新しいエラーコード**：`BAD_SIGNATURE`、`STALE`、`REPLAY`、`BAD_KEY`、`E2E_PROTOCOL`、`E2E_BAD_SIGNATURE`、`E2E_KEY_MISMATCH`、`E2E_REPLAY`。`NOT_PAIRED` は「この鍵はペアリングされていない」を意味します。
- **アップグレード注意**：旧ペアリング記録には鍵がないため、一度だけ再ペアリングします。被制御側で `rtf pair`、制御側で `rtf call <host:port> pair <コード> --agent <名前> --code <ペアコード> --instance <名前>`。以後はネットワーク変更やホスト名変更で再ペアリング不要です。
- **暗号コンポーネント同梱**：両ツールは `CryptoAuth.RsaSha256` を使用（本リポジトリの `SecureLink/CryptoAuth.RsaSha256`）。
- **セルフテスト 70 項目**（旧 64）：第 15 グループ追加 — 鍵付きペアリング、改名後も受理、改ざん拒否、リプレイ拒否、未知の鍵拒否、未署名の未知名拒否。

## アセット

| ファイル | SHA-256 |
|---|---|
| [remotetoolface-1.7.0-macos-arm64.tar.gz](https://github.com/18040659483r0-pixel/RemoteToolFace/releases/download/v1.7.0/remotetoolface-1.7.0-macos-arm64.tar.gz) | 98aeea13d5e4f3d9d034d439bf37327ce6730b3d95e5f9825c937ec2f663cd42 |
| [remotetoolface-1.7.0-winx64.tar.gz](https://github.com/18040659483r0-pixel/RemoteToolFace/releases/download/v1.7.0/remotetoolface-1.7.0-winx64.tar.gz) | 201ca3c70a6fe6a96094df91875223d6825e457e102fd1dba1e43b3be054dd31 |
