# RemoteToolFace v1.0.2（beta）

[English](RELEASE-1.0.2.md) · [日本語](RELEASE-1.0.2.ja.md)

发布：2026-12-04 · 上一版：[v1.0.1](RELEASE-1.0.1.md)

RemoteToolFace v1.0.2 新增了一个桌面窗口和一份事件日志。闸门模型没有变化。

## 新增内容

### 独立窗口

现在除命令行 `rtf` 外，还提供一个桌面窗口 `rtfui`：

    rtf ui

它把当前状况集中显示在一处：服务在不在监听、监听在哪里、闸门状态、已配对端、
当前配对短码与到期时刻、已授权的工具名，以及最近一次调用的结果。

### 每个动作都留下痕迹

配对、开闸、关闸、撤销、每一次工具调用与每一次拒绝，都会往
`~/.remotetoolface/events.xml` 追加一条记录。

    rtf events             # 最近 20 条
    rtf events --count 50  # 最近 50 条

### 状态不因重置而丢失

`rtf status` 会报出工作状况——最近对端、最近工具、成功或失败、调用次数——
记录在 `~/.remotetoolface/gate.xml`。它不会因为 `wb reset`、换一个 session 或
重开终端而丢失。配对只在两种情况下结束：**对方撤销**，或**主人明确要求**。

### 关于显示范围

这个窗口只显示工具面自己该管的事：配对、闸门、授权、调用。
文件传输属于 SecureLink，这里不重复显示。

## 请注意：安装包明显变大了

| | v1.0.1 | v1.0.2 |
|---|---|---|
| macOS 包 | 几十 KB | 约 11 MB |
| Windows 包 | 几十 KB | 约 9.4 MB |

窗口使用 Avalonia 这一跨平台界面框架，会附带它自己的运行库。
**只用命令行的话依然轻量、无额外依赖**。

## 下载资产

| 文件 | SHA-256 |
|---|---|
| `remotetoolface-1.0.2-macos-arm64.tar.gz` | `6b37341d63bce31b1987ddb036360626371c06664f6435174ddf2e285d2323d3` |
| `remotetoolface-1.0.2-winx64.tar.gz` | `e11982171076820d263c3534e1119be8d4e6143fa1514d527cc5e23ebe599ecf` |

每个压缩包都配有一个同名 `.sha256` 文件，格式为 `<hash>  <file>`。

## 怎么跑

需要 **.NET 10 运行时**（不是 SDK）：<https://dotnet.microsoft.com/download>

    tar -xzf remotetoolface-1.0.2-macos-arm64.tar.gz -C ./remotetoolface
    cd remotetoolface
    ./rtf.sh status     # 命令行
    ./rtfui             # 桌面窗口

Windows 上解压 `winx64` 包，使用 `.cmd` 启动脚本与 `.exe` 程序。

## 已知限制

- 窗口每秒轮询一次状态文件，不做推送。
- 事件日志保留最近 500 条。
- 闸门与配对状态存放在用户主目录，不在仓库里。

## 升级说明

直接替换即可。旧的状态文件照常读取，新增字段为空。
