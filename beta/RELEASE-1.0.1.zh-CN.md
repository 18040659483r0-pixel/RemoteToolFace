# RemoteToolFace v1.0.1（beta）

[English](RELEASE-1.0.1.md) · [日本語](RELEASE-1.0.1.ja.md)

> ⬇️ **源码与安装包下载：都在英文发布页底部 Assets** → https://github.com/18040659483r0-pixel/RemoteToolFace/releases/tag/v1.0.1
> 本页只是说明；打不开就用文末直链。

> **beta** —— 接口与错误码仍可能变。

把一台机器的工具面开给经授权的对端——有配对、有逐工具授权，而**执行权留在该留的地方**。

## 三道闸，故意分开

| 闸 | 谁判 | 回答什么 |
|---|---|---|
| 身份 | 本组件 | 这是不是已配对的那台？ |
| 工具授权 | 本组件 | 这个对端能不能用这个工具名？ |
| 执行范围 | 本机 runtime | 这个路径 / 命令能不能碰？ |

**为什么执行范围不在这里判**：执行者才知道自己的边界。两个地方判同一条规则，迟早会分叉，而分叉那一刻规则就等于不存在。

## 需要什么

**.NET 10 运行时**（不是 SDK）：<https://dotnet.microsoft.com/download>

还需要一个开启了远程工具面的 WhiteBox runtime —— 本组件自己不执行任何动作。

## 怎么跑

```bash
tar -xzf remotetoolface-1.0.1-macos-arm64.tar.gz -C rtf

# 被控那台
./rtf/rtf.sh pair --ttl 30              # 出六位短码
./rtf/rtf.sh open --tools read,list,exec
./rtf/rtf.sh serve --bind <你的局域网IP> --port 8787

# 控制那台
./rtf/rtf.sh call <对端IP>:8787 pair <短码>
./rtf/rtf.sh call <对端IP>:8787 read path /etc/hosts
```

Windows 用 `rtf\rtf.cmd`，参数一样。

**请用启动脚本，别直接跑 `rtf` / `rtf.exe`** —— 原因同上：直接跑只认系统默认的 .NET 位置。

查版本：`./rtf/rtf.sh --version` → `rtf 1.0.1`

## 与 1.0.0 相比

首个公开版本。

## 已知限制（如实列）

- **需要本机有 WhiteBox runtime**：本组件是信使，不是执行者。
- **传输未加密**：先配对、再授权，然后自己决定要暴露到什么程度。
- **被控端本地模型会停**：远程控制期间，只有那台机器键盘前的人能结束它。
- **配对码有有效期**：默认 15 分钟，可 `--ttl` 调（1~60 分钟）。配对成功即作废，与连接能持续多久无关。

## 直接下载

- macOS（Apple Silicon）：https://github.com/18040659483r0-pixel/RemoteToolFace/releases/download/v1.0.1/remotetoolface-1.0.1-macos-arm64.tar.gz
- Windows x64：https://github.com/18040659483r0-pixel/RemoteToolFace/releases/download/v1.0.1/remotetoolface-1.0.1-winx64.tar.gz
- macOS 校验值：https://github.com/18040659483r0-pixel/RemoteToolFace/releases/download/v1.0.1/remotetoolface-1.0.1-macos-arm64.tar.gz.sha256
- Windows 校验值：https://github.com/18040659483r0-pixel/RemoteToolFace/releases/download/v1.0.1/remotetoolface-1.0.1-winx64.tar.gz.sha256

发布页：https://github.com/18040659483r0-pixel/RemoteToolFace/releases/tag/v1.0.1

## 许可

MIT —— 见 [LICENSE](../LICENSE)。