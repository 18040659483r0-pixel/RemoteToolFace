# RemoteToolFace v1.1.1（beta）

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.1.1/beta/RELEASE-1.1.1.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.1.1/beta/RELEASE-1.1.1.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.1.1/beta/RELEASE-1.1.1.ja.md)

发布：2026-12-06 · 上一版：[v1.0.2](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.1.1/beta/RELEASE-1.0.2.md)

这一版让远端调用可诊断、让信任状态跨会话存活，并把桌面窗口变成起服务的前提。

## 这一版改了什么

- **失败的调用也带输出。** 远端工具失败时，回执里同时给出错误码与工具的 stdout/stderr。以前只说「原因见输出」却什么都没附，每次失败都得多发一条命令才查得清。
- **退出码分类。** rtf call 按错误类返回 10（受控模式没开）、11（未配对）、12（工具未授权）、13（参数不合规）、14（工具跑了但失败）、15（越出允许范围）、17（本机规则拒绝）。脚本不必再靠读文本判断成败。
- **参数逐字传。** --command-file 从文件读命令正文，--request 从文件读整条 call 元素。美元符、竖线、引号、尖括号与中文路径穿过两层 shell 都不变。
- **对端登记表。** rtf peers 列出本机连过哪些对端：何时配对、对方授权了哪些工具、上次成没成。--probe 只问平台与版本，不执行任何工具、不改闸门。
- **状态分两栏。** rtf status 把 server（谁能连我）与 client（我连过谁）分开，新 session 一眼能分出「从没配过」和「配过又被撤销」。
- **按平台选 shell。** --shell auto 按对端平台包装 exec 命令：Windows 走 PowerShell 编码命令，其余走 sh -c。
- **调用流水。** rtf calls 显示最近调用（对端、工具、耗时、成败），落在 ~/.remotetoolface/calls.xml。
- **批量调用。** rtf batch 一次发多条、逐条报结果，一条失败不影响后续。
- **远端写入。** rtf put 把本地文件送到对端，内容逐字、转义由程序负责。
- **窗口闸门。** 窗口没在跑时 rtf serve 拒绝起服务（退出码 3）；确要无窗口运行时加 --no-ui，跳过会被记进事件日志。

## 资产

| 文件 | SHA-256 |
|---|---|
| remotetoolface-1.1.1-macos-arm64.tar.gz | 731fd3146c07a0be18471937ce3cd9a662ba458935886bc910c86a108f0d3117 |
| remotetoolface-1.1.1-winx64.tar.gz | aea0fa303c5b490a90504d131d0c431778bd98777580bbb45770ef44ee8cc8e6 |

两个包都是框架依赖（需先装 .NET 10 运行时）。解包到目录，先 rtf ui 打开状态窗口，再 rtf serve 开始接受调用。
