# RemoteToolFace v1.5.0（beta）

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.0/beta/RELEASE-1.5.0.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.0/beta/RELEASE-1.5.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.0/beta/RELEASE-1.5.0.ja.md)

发布：2026-12-16 · 上一版：[v1.4.0](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.4.0/beta/RELEASE-1.4.0.zh-CN.md)

这一版给控制端加了“自报姓名”（`--as`），让同一台机器上的两个控制端分得开；并补了四角色隔离实测（A 控 C、B 控 D）。

## 这一版改了什么

- **控制端自报姓名 `--as`。** 同一台机器上的两个控制端机器名是同一个 —— 受控端会把它们认成同一个对端，谁配对过另一个也能用。现在 `rtf call` / `rtf batch` 支持 `--as 名字`，受控端按这个名字记录与核对。同机的另一个控制端来连，就算知道实例名与配对码，也会被拒 `NOT_PAIRED`。不填 `--as` 仍是旧行为（用机器名）。
- **四角色隔离实测。** TESTING.md 第五节：A 控 C、B 控 D —— A、B 同处一室，C、D 同处一室。A 到 C、B 到 D 五个基础工具（read / list / write / edit / exec）逐条成功；串门一律被拒 `NOT_PAIRED`；配对码错 `BAD_CODE`；实例名错 `AGENT_MISMATCH`。
- **自测 58 项**（原 55 项）：新增第 13 组 —— 同机两个控制端靠自报姓名区分。
- **1.4.0 以来一并收进来的**：一份技能被多个 WB 实例共用（实例名册、`rtf attach`、`--instance` 路由）；窗口程序自带服务（`rtfui`）；运行时连接口按 WB-AGENT 实例名命名，每个实例各有一个 `face-<名>.sock`。

## 资产

| 文件 | SHA-256 |
|---|---|
| remotetoolface-1.5.0-macos-arm64.tar.gz | a920b50463683d1cde37e6695976f541948253fb08489ac47a72ed9d4bc2678b |
| remotetoolface-1.5.0-winx64.tar.gz | 0709568e84c644dd96de8fe4edfa488cf04c77b571d800cccadffdf8ffadd1fa |

两个包都是框架依赖（需先装 .NET 10 运行时）。解包到目录，先 `rtf ui` 打开窗口，再 `rtf serve` 接收。
