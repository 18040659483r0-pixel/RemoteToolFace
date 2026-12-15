# RemoteToolFace v1.4.0（beta）

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.4.0/beta/RELEASE-1.4.0.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.4.0/beta/RELEASE-1.4.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.4.0/beta/RELEASE-1.4.0.ja.md)

发布：2026-12-16 · 上一版：[v1.1.1](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.1.1/beta/RELEASE-1.1.1.md)

这一版加入多实例身份（WB-AGENT 实例名 + 配对码）、一对多已配对端、按对端统计，并补了 TESTING.md。

## 这一版改了什么

- **多实例身份。** 信封加 `Agent` / `Code`。`rtf serve --agent 实例名 --code 六位码` 在服务端设定；`rtf call` / `rtf batch` 传 `--agent` 与 `--code`。名字不符拒 AGENT_MISMATCH（退出码 19），配对码不符拒 BAD_CODE（退出码 20）；探询回包带实例名。
- **一对多。** 闸门改对端名册 —— 可同时配对多个对端，每个对端各有自己的授权与开关。`rtf open / close / revoke` 支持 `--peer 对端名`（不给 = 全部）；请求按该对端自己的授权表判。`rtf status` 列出全部已配对端。
- **按对端统计。** 每个已配对端各记成功次数、最近工具与成败；`rtf status` 与窗口逐端显示。
- **TESTING.md。** 如何测试：单元自测（55 项）与四实例隔离实测（A 控制 B/C/D；五个基础工具）。

## 资产

| 文件 | SHA-256 |
|---|---|
| remotetoolface-1.4.0-macos-arm64.tar.gz | 545390d9a88e60277277258aa1fc39aa7bee7d2fb5fdb2f3379492bbda85e065 |
| remotetoolface-1.4.0-winx64.tar.gz | 71eba3d9c5e3471c1fef8ea885f75a014839a2d7b0590923e188c6ab91ac8b1b |

两个包都是框架依赖（需先装 .NET 10 运行时）。解包到目录，先 rtf ui 打开窗口，再 rtf serve。
