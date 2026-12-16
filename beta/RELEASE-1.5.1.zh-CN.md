# RemoteToolFace v1.5.1（beta）

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.1/beta/RELEASE-1.5.1.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.1/beta/RELEASE-1.5.1.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.1/beta/RELEASE-1.5.1.ja.md)

发布：2026-12-16 · 上一版：[v1.5.0](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.0/beta/RELEASE-1.5.0.zh-CN.md)

适配新版 WhiteBox（v1.3.3.00+）的端点口径：端点不再预建、不再固定在 HOME，只在进入受控模式那一刻按实例名建在实例自己的 state 目录里。

## 这一版改了什么

- **端点位置变了。** WhiteBox v1.3.3.00+ 在进入 `remote_control_mode{state:on,instance:<名字>}` 时才建 `<实例配置目录>/state/remote-tool/face-<实例名>.sock`（同名 `.token` / `.xml` / `.audit.log`）；退出受控即停即删。启动参数 `--instance` 和环境变量 `WB_INSTANCE` 已撤。
- **`rtf attach <实例名> [实例配置目录]`** 按新路径自动找端点（新增 `LocalEndpointLocator`）；默认客户端不再写死 HOME 路径；旧的 `~/.agentruntime/remote-tool` 只作兜底。
- **文档同步。** SKILL.md 与 TESTING.md 去掉「每个实例一个自己的 HOME」的旧说法（Windows 上本来就分不开）。
- **自测 64 项**（原 58 项）：新增第 14 组 —— 按实例名找端点、实例名安全化、令牌路径推导。
- **两套环境四角色隔离实测**：A、B 在同一套控制端环境，C、D 在同一套受控端环境。A→C、B→D 五个工具（read / list / write / edit / exec）逐条成功；串门一律 `NOT_PAIRED`；错配对码 `BAD_CODE`；错实例名 `AGENT_MISMATCH`；不自报姓名 `NOT_PAIRED`。

## 资产

| 文件 | SHA-256 |
|---|---|
| remotetoolface-1.5.1-macos-arm64.tar.gz | aff4ca3f15cbc919f4b4812029d2416ef5dd82527abb6365f06010f9778c16e5 |
| remotetoolface-1.5.1-winx64.tar.gz | d9646e1b0b96fc4d37c13a45550e0cc8509cea5a6edb21820c85d407c64261ad |

两个包都是框架依赖（需先装 .NET 10 运行时）。解包到目录，先 `rtf ui` 打开窗口，再 `rtf serve` 接收。
