# RemoteToolFace v1.7.0（beta）

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.7.0/beta/RELEASE-1.7.0.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.7.0/beta/RELEASE-1.7.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.7.0/beta/RELEASE-1.7.0.ja.md)

发布日期：2026-12-17 · 上一版：[v1.5.1](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.1/beta/RELEASE-1.5.1.md)

对端的身份从「机器名」改成了**长期钥匙**（v1.6.0），会话通道也**加密**了（v1.7.0）。

## 改了什么

- **按钥匙认人（v1.6.0）**：过去靠对端自报的机器名认人 —— 换网络后 macOS 会把主机名改成 `…-2`，对端就成了陌生人（`NOT_PAIRED`）。现在每端有一把长期 RSA 钥匙（`signing.key`，权限 600，与状态文件同目录；`RTF_SIGNING_KEY` 可改），身份号 `keyid` = 公钥 PEM 的 SHA-256 前 16 位。配对时交出公钥；每条请求带签名 + 时间戳（时间窗 ±120 秒）+ 一次性随机串（重放被拒）；收方按 `keyid` 找对端。机器名与 IP 只做标签。
- **会话加密（v1.7.0）**：握手 `ENC1HELLO` / `ENC1WELCOME` 各带一把临时 ECDH P-256 钥匙，且由长期钥匙签名（防中间人）；协商出的会话密钥把每一帧用 AES-256-GCM 加密，并带自增序号（重放被拒）。临时钥匙握手后即弃。服务端仍兼容老版明文客户端；客户端一律先试加密，对端不支持时报 `E2E_PROTOCOL`。
- **新错误码**：`BAD_SIGNATURE`、`STALE`、`REPLAY`、`BAD_KEY`、`E2E_PROTOCOL`、`E2E_BAD_SIGNATURE`、`E2E_KEY_MISMATCH`、`E2E_REPLAY`。`NOT_PAIRED` 现在指「这把钥匙没配过对」。
- **升级提示**：旧配对记录里没有钥匙，所以要**重新配一次**：受控端 `rtf pair` 出短码，控制端 `rtf call <host:port> pair <短码> --agent <名字> --code <配对码> --instance <名字>`。之后换网络、改机器名都不用再配。
- **内置加密组件**：两个工具都改用 `CryptoAuth.RsaSha256`（随本仓 `SecureLink/CryptoAuth.RsaSha256` 提供）。
- **自测 70 项**（原 64 项）：新增第 15 组 —— 带钥匙配对、换名仍认、篡改被拒、重放被拒、陌生钥匙被拒、未签名陌生名被拒。

## 资产

| 文件 | SHA-256 |
|---|---|
| [remotetoolface-1.7.0-macos-arm64.tar.gz](https://github.com/18040659483r0-pixel/RemoteToolFace/releases/download/v1.7.0/remotetoolface-1.7.0-macos-arm64.tar.gz) | 98aeea13d5e4f3d9d034d439bf37327ce6730b3d95e5f9825c937ec2f663cd42 |
| [remotetoolface-1.7.0-winx64.tar.gz](https://github.com/18040659483r0-pixel/RemoteToolFace/releases/download/v1.7.0/remotetoolface-1.7.0-winx64.tar.gz) | 201ca3c70a6fe6a96094df91875223d6825e457e102fd1dba1e43b3be054dd31 |
