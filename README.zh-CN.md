# RemoteToolFace

**把一台机器的工具面开给经授权的对端——有配对、有逐工具授权，而执行权留在该留的地方。**

[English](README.md) · [日本語](README.ja.md)

> **状态：v1.7.0（beta）** —— 接口与错误码仍可能变。

## 它是什么

让一台机器上的 AI 能操作另一台机器（读文件、跑命令、发网络请求），同时保证：**不知情的情况下动不了这台机器**，而且这件事在对方屏幕上看得见。

## 三道闸，故意分开

| 闸 | 谁判 | 回答什么 |
|---|---|---|
| 身份 | 本组件 | 这是不是已配对的那把钥匙？ |
| 工具授权 | 本组件 | 这个对端能不能用这个工具名？ |
| 执行范围 | 本机 runtime | 这个路径 / 命令能不能碰？ |

**为什么执行范围不在这里判**：执行者才知道自己的边界。两个地方判同一条规则，迟早会分叉，而分叉那一刻规则就等于不存在。

## 身份是钥匙，不是机器名（v1.6.0）

每端有一把长期 RSA 钥匙 —— `signing.key`（权限 600，与闸门文件同目录；`RTF_SIGNING_KEY` 可改路径）。它的身份号 `keyid` = 公钥 PEM 的 SHA-256 前 16 位。

- **配对时交出公钥**，此后按钥匙认人，不按名字。
- **每条请求都签名**：信封带 `KeyId`、`Timestamp`、`Nonce`、`Signature`。内容被改（`BAD_SIGNATURE`）、时间过期（`STALE`）、重放（`REPLAY`）都会被拒。
- **机器名与 IP 只是标签**：换网络、或 macOS 改了主机名（会加 `-2` 后缀），都不再让配对失效。
- **从 v1.5.1 或更早升级？** 旧配对记录里没有钥匙，要重新配一次：受控端 `rtf pair` 出短码，控制端 `rtf call <host:port> pair <短码> --agent <名字> --code <配对码> --instance <名字>`。

## 会话是加密的（v1.7.0）

- 握手（`ENC1HELLO` / `ENC1WELCOME`）各带一把临时 ECDH P-256 钥匙，并**由长期钥匙签名** —— 中间人换不了它。
- 协商出的会话密钥把每一帧用 **AES-256-GCM** 加密，并带自增序号；重放或乱序的帧会被拒（`E2E_REPLAY`）。
- 临时钥匙握手后即弃。
- 服务端为兼容仍接受老版明文客户端；客户端一律尝试加密，对端不支持时报 `E2E_PROTOCOL`。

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
- **为兼容仍接受老版明文客户端**：全部对端都升到 v1.7.0，才有整条链路的加密。
- **被控端本地模型会停**：远程控制期间，只有那台机器键盘前的人能结束它。
- **配对码有有效期**：默认 15 分钟，可 `--ttl` 调。配对成功即作废，与连接能持续多久无关。
- **从 v1.5.1 或更早升级需要重新配一次**（旧配对记录里没有钥匙）。

## 目录里有什么

| 路径 | 内容 |
|---|---|
| `src/` | 三道闸、配对、钥匙签名、分派、runtime 客户端、监听 |
| `Cli/` | `rtf` 命令行 |
| `SelfTest/` | 70 项自测 |
| `dist/osx-arm64/`、`dist/win-x64/` | 预编译产物与启动脚本 |
| `SKILL.md` | 给 AI agent 看的使用说明 |
| `DESIGN.md` | 为什么这样造 |

## 自己验一遍

从源码构建需要把 SecureLink 仓克隆在同一个父目录下 —— 工程引用 `../../SecureLink/src/SecureLink.csproj`，共享的 `CryptoAuth.RsaSha256` 签名组件也在那里。

```bash
dotnet build src/RemoteToolFace.csproj -c Debug
dotnet build Cli/Cli.csproj -c Debug
dotnet run --project SelfTest/SelfTest.csproj -c Debug   # 应为 PASS 70 · FAIL 0
```

## 下载

预编译产物挂在每个 release 上：见
<https://github.com/18040659483r0-pixel/RemoteToolFace/releases/latest> 的 **Assets**。

## 许可

MIT —— 见 [LICENSE](LICENSE)。
