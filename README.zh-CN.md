# RemoteToolFace

**把一台机器的工具面开给经授权的对端——有配对、有逐工具授权，而执行权留在该留的地方。**

[English](README.md) · [日本語](README.ja.md)

> **状态：v1.1.1（beta）** —— 接口与错误码仍可能变。

## 它是什么

让一台机器上的 AI 能操作另一台机器（读文件、跑命令、发网络请求），同时保证：**不知情的情况下动不了这台机器**，而且这件事在对方屏幕上看得见。

## 三道闸，故意分开

| 闸 | 谁判 | 回答什么 |
|---|---|---|
| 身份 | 本组件 | 这是不是已配对的那台？ |
| 工具授权 | 本组件 | 这个对端能不能用这个工具名？ |
| 执行范围 | 本机 runtime | 这个路径 / 命令能不能碰？ |

**为什么执行范围不在这里判**：执行者才知道自己的边界。两个地方判同一条规则，迟早会分叉，而分叉那一刻规则就等于不存在。

## 它不做什么

- **不自己执行任何动作** —— 它是信使，把请求转给本机 runtime。
- **不做多个控制端的排队调度** —— 那是更外层的事。

## 快速开始

需要 **.NET 10 运行时**（不是 SDK）和一个开启了远程工具面的 WhiteBox runtime。

```bash
# 被控那台
./rtf/rtf.sh pair --ttl 30              # 出六位短码
./rtf/rtf.sh open --tools read,list,exec
./rtf/rtf.sh serve --bind <你的局域网IP> --port 8787

# 控制那台
./rtf/rtf.sh call <对端IP>:8787 pair <短码>
./rtf/rtf.sh call <对端IP>:8787 read path /etc/hosts
```

> **请用启动脚本**（`rtf.sh` / `rtf.cmd`），别直接跑 `rtf`。直接跑只认系统默认的 .NET 位置。

## 顺序不能反

被控端**先报参数（IP / 端口 / 短码），最后才开受控模式**。

因为受控模式一开，那台机器的本地模型就停跑、输入区锁定——那一刻它没法再告诉对方参数。反过来就死锁。退出靠键盘前的人按 ⌘ESC（Windows 上是 Ctrl+ESC）。

## 已知限制（如实列）

- **需要本机有 WhiteBox runtime**：本组件是信使，不是执行者。
- **传输未加密**：先配对、再授权，然后自己决定要暴露到什么程度。
- **被控端本地模型会停**：远程控制期间，只有那台机器键盘前的人能结束它。
- **配对码有有效期**：默认 15 分钟，可 `--ttl` 调。配对成功即作废，与连接能持续多久无关。

## 目录里有什么

| 路径 | 内容 |
|---|---|
| `src/` | 三道闸、配对、分派、runtime 客户端、监听 |
| `Cli/` | `rtf` 命令行 |
| `SelfTest/` | 40 项自测 |
| `dist/osx-arm64/`、`dist/win-x64/` | 预编译产物与启动脚本 |
| `SKILL.md` | 给 AI agent 看的使用说明 |
| `DESIGN.md` | 为什么这样造 |

## 自己验一遍

```bash
dotnet build src/RemoteToolFace.csproj -c Debug
dotnet build Cli/Cli.csproj -c Debug
dotnet run --project SelfTest/SelfTest.csproj -c Debug   # 应为 PASS 40 · FAIL 0
```

## 下载

预编译产物挂在每个 release 上：见
<https://github.com/18040659483r0-pixel/RemoteToolFace/releases/latest> 的 **Assets**。

## 许可

MIT —— 见 [LICENSE](LICENSE)。