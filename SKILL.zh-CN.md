# RemoteToolFace — 把本机的工具面开给经授权的远端

[English](SKILL.md) · [中文](SKILL.zh-CN.md) · [日本語](SKILL.ja.md)

## ⚠️ 第 0 步 · 先开窗口（硬闸门，不做完不许继续）

**`rtf serve` 之前必须先 `rtf ui` 打开窗口。窗口没在跑时，`rtf serve` 会直接拒绝起服务并返回退出码 3，同时打出提示。**

- 打开窗口：`rtf ui`（同目录里应有 `rtfui` 或 `rtfui.exe`）
- 真的没有图形环境时：`rtf serve --no-ui` 显式跳过；跳过会被记进事件（`ui-gate-bypassed`），事后可查
- 为什么立这道闸门：窗口是独立进程，命令行不去拉它，它就永远不出现 —— 2026-12-04 控 002 那次桌面空着，就是因为它从没被拉起来。窗口在，主人才能在你动这台机器时**看见**；看不见 = 不知情 = 等于偷。
- 顺序：`rtf ui` → 看见窗口 → `rtf serve`。**把这一步当铁律，不做完不要往下走。**
- **2026-12-16 起：窗口自己带服务** —— 打开窗口（`rtfui` / `rtfui.exe`，或 `rtf ui`）时会在后台自动起服务（端口取环境变量 `RTF_PORT`，默认 8787；`RTF_BIND` 同），关掉窗口即停。**默认入口就是窗口程序本身**，不需要再另开终端敲 `rtf serve`；`rtf serve` 仍保留（`--no-ui` 老用法照旧）。

## 什么时候用它

- 要让另一台机器上的 AI 操作这台机器（读文件、跑命令、发网络请求）；
- 但**必须**保证：不知情的情况下动不了这台机器；
- 需要「谁在动我的电脑」在界面上看得见。

## 它不做什么

- **不自己执行任何动作** —— 它只是信使，把请求转给本机 runtime，由 runtime 执行；
- **不判断「这个路径能不能碰」** —— 那是 runtime 的事，执行者才知道自己的边界；
- **不做多个控制端的排队调度** —— 那是更外层的事。

## 两道本机闸

1. **身份**：只有已配对的那个节点能发请求，别的机器冒充会被拒；
2. **工具授权**：这个对端能用哪些工具名（如 `read`、`exec`）。

第三道「执行范围」（哪些路径、哪些命令）由 runtime 判。

## 两种角色

**被控端**（这台机器要被操作）：

```
rtf pair                                   生成六位短码（默认 15 分钟有效）
rtf accept <对端标识> <短码>               对方反过来配对时用
rtf open --tools read,list,exec            开闸，只授权这几个工具
rtf serve --bind <局域网IP> --port 8787    起服务
rtf close                                  关闸
rtf revoke                                 撤销配对
```

**控制端**（去操作别人）：

```
rtf call <对端IP:端口> pair <短码>
rtf call <对端IP:端口> read path /etc/hosts
rtf call <对端IP:端口> exec command "uname -s"
rtf call <对端IP:端口> web_fetch url https://example.com
```

## 多实例身份：WB-AGENT 名称 + 配对码（2026-12-15 新增）

同一台主机上可能同时跑多个 WB 实例。`IP:端口` 不够 —— 再加两样：

- **实例名**（`--agent`）与 **配对码**（`--code`）：被控端 `rtf serve` 时设定，控制端调用时随信封带上；
- 对不上就拒：`AGENT_MISMATCH`（退出码 19）· `BAD_CODE`（退出码 20）。

**被控端**：

```
rtf serve --bind <IP> --port 8787 --agent wb-mac-1 --code 123456
```

不给 `--code` 会自动生成六位数字并在启动时打印。设了 `--agent` 后，每条非探询请求都必须带对的名字与配对码（探询 ping 不受限 —— 它无副作用）。

**控制端**：

```
rtf call <对端IP:端口> read path /etc/hosts --agent wb-mac-1 --code 123456
rtf batch <对端IP:端口> --file calls.xml --agent wb-mac-1 --code 123456
```

不填 `--agent` = 旧行为（不校验）。

## 控制端自报姓名：`--as`（2026-12-16 新增 · v1.5.0）

**同一台电脑上跑两个控制端时（A 与 B 同处一室），机器名是同一个 —— 受控端会把它们认成同一个对端**：谁配对过，另一个也能用，等于授权被共用。

`--as 名字` 让控制端自报姓名，受控端按这个名字认人：

    rtf call 127.0.0.1:19661 pair 550023 --as wb-a --agent wb-c --code 333333
    rtf call 127.0.0.1:19661 read path /etc/hosts --as wb-a --agent wb-c --code 333333
    rtf batch 127.0.0.1:19661 --file calls.xml --as wb-a --agent wb-c --code 333333

- 配对时用 `--as wb-a`，受控端就把它记成 wb-a；之后只有这个名字的请求才放行；
- 同机的另一个控制端 wb-b 来连这台受控端 ⇒ `NOT_PAIRED`（未配对节点），知道实例名与配对码也进不来；
- 不填 `--as` = 旧行为（用机器名当名字）。

四角色隔离实测（A 控 C、B 控 D；A/B 同机、C/D 同机）见 TESTING.md 第五节。

## 一对多：一台 WB 同时被多个控制端配对使用（2026-12-16 新增 · v1.3.0）

以前闸门只记**一个**已配对端、**一张**授权表 —— 第二个控制端来配对会把第一个顶掉。现在改成对端名册：每个对端有自己的授权、自己的开关。

- `rtf accept <对端标识> <短码>` —— 可反复执行，逐个往名册里加对端；
- `rtf open --tools read,exec [--peer 对端]` —— 不给 `--peer` = 对全部已配对端开闸（同一份授权）；给 `--peer` = 只开那一个，授权也只给它；
- `rtf close [--peer 对端]` / `rtf revoke [--peer 对端]` —— 同样可指定单个对端，不给就对全部；
- 请求进来时按 **这个对端自己** 的授权表判（B 有 read 不等于 C 也有）；
- `rtf status` 的「已配对端」会列出全部对端与数量，并**逐个给出该对端自己的统计**（成功几次 · 最近用什么工具 · 成没成）；窗口里同样逐行显示；
- 窗口（`rtf ui`）里「已配对端」逐个显示：`对端名 · 已开闸/未开闸 · 它自己的授权`；另加「我连过的对端」一栏（控制端视角列出多个）。

## 工具名是 WB 的真实名字，不是分类

**远端能调的十个**：

`read` `list` `write` `edit` `exec` `web_fetch` `web_search` `http_request` `web_download` `web_search_extract`

**远端调不了的三个**（会被拒）：

`index` `scope` `remote_control_mode`

**为什么 `remote_control_mode` 不给外部**：它是开关本身。给了等于把锁的钥匙递给门外的人。

## 受控模式（最容易搞错的地方）

被控端的 runtime 端点**只在受控模式开着时工作**，否则一律回 `GATE_CLOSED`。

受控模式一开：**本地模型停跑、输入区锁定**，只有人按 ⌘ESC（或连按两次 Esc）才能退出。

所以跨机顺序必须是：

1. 被控端先报 IP、端口、短码；
2. 控制端配对；
3. 被控端开闸（`open`）；
4. **最后**才开受控模式。

**反过来就死锁**：它开了模式就没法告诉我们参数了。

## 命令行的三个实用开关（2026-12-06 新增 · v1.0.4）

- `rtf call <对端> <工具> ... --summary` —— 只打一行结论（ok/code/rc/chars），适合脚本判成败；
- `rtf call <对端> <工具> ... --xml` —— 只打原始回执，便于机器解析；
- `rtf call <对端> <工具> ... --max-chars N` —— 输出由 CLI 自己截断（默认 4000），**调用方不要再接 `| head`**。

## 失败时也带输出（2026-12-06 · v1.0.4）

远端工具失败时，回执里**一定带 `<Output>`**（stdout/stderr/exit 都在里面），不再只有一句"原因见输出"。这是 OC 复盘点名的头号问题：001 与 002 两场真实调用里，11 次失败全是盲的。

## 退出码（2026-12-06 · v1.0.4）

`rtf call` 按错误类返回真实退出码，不再靠读文本猜：

| 码 | 含义 |
|---|---|
| 0 | 成功 |
| 10 | 受控模式没开（GATE_CLOSED） |
| 11 | 未配对（NOT_PAIRED） |
| 12 | 工具未授权（TOOL_NOT_GRANTED） |
| 13 | 参数不合规（INVALID_ARGS） |
| 14 | 工具跑了但失败（TOOL_FAILED） |
| 15 | 越出允许范围（SCOPE_DENIED） |
| 17 | 本机规则拒绝（POLICY_DENIED） |
| 19 | 实例名不符（AGENT_MISMATCH） |
| 20 | 配对码不符（BAD_CODE） |
| 1 | 其它失败 |

**不要**在 `rtf call` 后面接 `| head` —— 那样退出码会变成 head 的 0，远端失败会显示成功。

## 把本地文件写到远端（2026-12-06 · v1.0.4）

```
rtf put <host:port> <本地文件> <远端路径>
```

内容从本地文件逐字读、转义由程序做 —— 不再靠 `exec` 拼 PowerShell heredoc，也不会把 `E:\...` 写成本地怪文件。验收：远端文件与本地逐字一致。

## 按平台选 shell · 版本握手 · 调用流水（2026-12-06 · v1.1.0）

**命令按对端平台包装（`--shell`）**：

```
rtf call <对端> exec --shell auto|powershell|cmd|sh|raw --command-file cmd.txt
```

- `auto`（默认）按登记表里记的对端平台选：Windows → `powershell -NoProfile -EncodedCommand <base64>`，Mac/Linux → `sh -c '...'`；
- PowerShell 走 base64 编码命令，`$ | " < >` 一个都不会被远端 shell 吃 —— 002 那场 44 次 `cmd /c` 折腾的正解；
- 不知道对端平台时会明确提示「先跑一次 `rtf peers --probe`」。

**版本握手**：`rtf peers --probe` 会把对端的平台与版本记进登记表，`rtf peers` 里显示「平台 / 版本」—— 调用前就能发现「对面还是旧版」。

**调用流水**：`rtf calls [--count N]` 显示最近 N 条（默认 10）：时间 / 对端 / 工具 / 耗时 / 成败。落 `~/.remotetoolface/calls.xml`，上限 200 条自动滚动。与 `peers.xml` 分工：peers 是每个对端「最后怎样」，calls 是「每一次都怎样」。

## 一次发多条调用（2026-12-06 · v1.0.4）

```
rtf batch <host:port> --file <calls.xml> [--summary]
```

- 文件形状：`<calls>` 下若干 `<call><name>工具</name>…</call>`；
- runtime 仍**逐条执行**（收一条执行一条），一条失败不影响后续；
- `--summary` 每行报一条结论；不加则打出完整 `BatchResults`；
- 整体退出码：全部成功 0，有任一条失败 1；
- 用途：002 那场 session 64 次调用可压成十几次本地 exec，turn 数省一半。

## 命令正文走文件，不过双层引号（2026-12-06 · v1.0.4）

含 `$`、`|`、`"`、`<`、`>` 或中文路径的命令，不要拼在命令行里：

- `rtf call <对端> exec --command-file /path/to/cmd.txt` —— 命令正文逐字从文件读；
- `rtf call <对端> --request /path/to/call.xml` —— 整条 `<call>` 元素从文件读，零转义。

两条都绕开本地与远端两层 shell，实测中文路径与竖线按字节原样到达。

## 对端登记表与状态两栏（2026-12-06 · v1.0.4）

- `rtf peers` —— 列出我连过的对端：配对于何时、对方授权了什么、最近成没成；
- `rtf peers --probe` —— 逐个探「还在不在」：发一条**无副作用**的探询，只问平台/版本/状态。
  **不执行任何工具、不改闸门、不重新配对**；未配对的对端拿不到授权清单（那是它的隐私）。
- `rtf status` —— 分两栏：`[server]` 别人连我 / `[client]` 我连过谁；
- 登记表落 `~/.remotetoolface/peers.xml`（与 `gate.xml` 同一目录），`wb reset` 不动它；
- **登记表只记「我连过谁、成没成」，不含任何令牌** —— 拿到它也不能连上对端，真要连仍得过对方配对与授权闸；
- **连不上也会记一笔**（lastError=UNREACHABLE）—— 「上次为什么失败」正是这张表要回答的。

## 工作状况与跨 session 续连（2026-12-04 新增）

`rtf status` 现在报**两组**信息，别只看第一组：

| 组 | 回答什么 | 字段 |
|---|---|---|
| 闸门状态 | **能不能用** | 状态 / 已配对端 / 已授权工具 |
| 工作状况 | **上次做到哪** | 最近对端 / 最近通信 / 最近工具 / 最近结果 / 成功次数 |

**为什么要有第二组**：闸门状态只说「开没开」，说不出「上次跟谁、调了什么、成没成」。新 session 醒来只看到 `Unpaired` 时，分不清是「从没配过」还是「配过但被撤销了」——那就要从头再问一遍主人。有了第二组，一眼就知道该不该续连、续到哪。

**状态落在哪**：`~/.remotetoolface/gate.xml`（环境变量 `RTF_GATE_FILE` 可改）。**在家目录，不在工作区**。

**断连规矩（主人 2026-12-04 定）**：

- ✅ `wb reset` **不清**连接状态 —— 它清的是事件流，碰不到家目录里的状态文件；
- ✅ 换 session、重开终端、重启电脑，状态都还在；
- ❌ 只有两种情况该断：**对方主动撤销**，或**主人明确通知你断开**；
- ❌ 不许因为「换了新 session」「觉得该重来」就 `rtf revoke`。

**新 session 续连三步**：

```
rtf status                                  # ① 看工作状况：上次跟谁、做到哪
rtf status                                  # ② 看闸门：PairedOpen 才能直接干活
rtf open --tools read,list,exec             # ③ 若 PairedButClosed，重新开闸即可（不用重配对）
```

注意：`PairedButClosed` 不需要重新配对 —— 配对关系还在，只是闸没开。只有 `Revoked` / `Unpaired` 才要重新走配对。

## 常见错误码

分两组：**我方自己的**（配对与授权层）与 **runtime 的**（执行层）。分清楚才知道该找谁。

### 我方产生的（RemoteToolFace）

| 码 | 含义 | 怎么办 |
|---|---|---|
| `NOT_PAIRED` | 未配对或已撤销 | 先 `rtf pair` / `rtf accept` |
| `TOOL_NOT_GRANTED` | 这个工具没授权给这个对端 | `rtf open --tools ...` 加授权 |

### runtime 产生的（十一个，封闭集）

| 码 | 含义 | 怎么办 |
|---|---|---|
| `GATE_CLOSED` | 受控模式没开（默认状态） | 让对方开受控模式 |
| `LOCAL_TURN_ACTIVE` | 受控模式开了，但本地还在收尾上一轮 | 稍后重试**同一条**，别并行重发 |
| `BAD_REQUEST` | 帧 / XML / 必填字段不合形状 | 检查自己这一侧的信封 |
| `BAD_TOKEN` | 本机令牌不符 | 重读 `face.token` |
| `UNKNOWN_TOOL` | 工具名未登记 | 检查工具名拼写 |
| `TOOL_NOT_EXPOSED` | 已登记但不外露（`index` / `scope` / `remote_control_mode`） | 改用外露的十个 |
| `INVALID_ARGS` | 参数体检没过（**含缺 `path` / 缺 `command`**） | 按 message 修参数 |
| `POLICY_DENIED` | runtime 规则拒绝（受保护目标 / 提权 / 凭据） | 不要重试同一目标 |
| `SCOPE_DENIED` | 越出配置的允许范围（路径不在根下 / 程序名未授权） | 换允许的路径，或请对方改配置 |
| `TOOL_FAILED` | 工具跑了但失败（非 0 退出 / 目标不存在） | **这是结果，不是拒绝**，原样带回 |
| `INTERNAL` | 运行时内部异常 | 带 message 报给对方 |

**`INVALID_ARGS` 与 `SCOPE_DENIED` 别搞混**（这是封版后补丁修的一处）：

- **缺参数**（`read` 只给 `symbol` 不给 `path`）→ `INVALID_ARGS`，是你自己写错了；
- **真越界**（路径不在允许根下、程序名没授权）→ `SCOPE_DENIED`，是配置挡住了。

以前缺参数会漏到工具层报 `TOOL_FAILED`，很容易被误读成「范围被挡了」，查半天查错方向。

**依据**：runtime 侧封版见 `whitebox/docs/FREEZE-1.2.2.md` 第六节（封版后补丁，协议未变、错误码集合未变、测试 1428/1428）。

## 坑

- **状态记录被并发覆盖**：发送端与接收端同时写状态文件时，临时文件名若固定为 `.tmp` 会撞车（实测「成功」被写成「失败」）。已改为「路径 + 进程号 + 随机串」。

- **配对码有有效期**：默认 15 分钟，可 `--ttl` 调（1~60 分钟）。异步通道要留够往返时间；
- **短码走公告板而不是人传**：人来回传话太慢，写进文件让对方取回更可靠；
- **防火墙要放行**：被控端起服务时勾「专用网络」，否则连不进来；
- **先报参数后开模式**：顺序错了就死锁；
- **总开关默认关**：`rtf open` 不开，什么请求都拒。


## 版本

**v1.7.0（beta）** —— 尚未定型，接口与错误码可能变。

v1.7.0 变更（2026-12-17）：会话通道加密 —— 握手 ENC1HELLO/ENC1WELCOME（临时 ECDH P-256 + 长期钥匙签名防中间人），之后每帧 AES-256-GCM 加密 + 自增序号防重放；服务端兼容老明文。自测 70 项。

v1.6.0 变更（2026-12-17）：签名身份 —— 身份由长期钥匙（signing.key）决定，配对时交公钥，每条请求签名 + 时间窗 + 防重放；机器名 / IP 只做标签。接入 CryptoAuth.RsaSha256 组件（随本仓 SecureLink/CryptoAuth.RsaSha256 提供）。

- v1.5.1 变更（2026-12-16）：适配新版 WB（1.3.3.00+）端点口径 —— 进入受控时按实例名建 `<实例配置目录>/state/remote-tool/face-<实例名>.sock`，退出即删；`rtf attach <实例名> [实例配置目录]` 按新路径自动找（旧 `~/.agentruntime/remote-tool` 兜底）；默认客户端不再写死 HOME。自测 64 项。

版本号单一来源：`Cli/Cli.csproj` 的 `<Version>`；查当前版本：`rtf.sh --version`。

## 编译产物（免编译直接用）

`dist/` 下有两个平台的产物：

```
dist/osx-arm64/     rtf.sh    rtf.dll    RemoteToolFace.dll    SecureLink.dll    *.json
dist/win-x64/       rtf.cmd   rtf.dll    rtf.exe    RemoteToolFace.dll    SecureLink.dll    *.json
```

**用启动脚本，别直接运行 `rtf` / `rtf.exe`。**

```bash
./dist/osx-arm64/rtf.sh status
dist\win-x64\rtf.cmd pair --ttl 30
```

**为什么必须使用脚本**：启动器会去系统默认位置寻找 .NET。如果 .NET 安装在非标准位置（例如用官方脚本装在 `~/.dotnet`），直接运行会误报「You must install .NET」。脚本会先探明 `dotnet` 的位置，再交给它运行 dll。

**运行时要求**：需要 **.NET 10 运行时**（不是 SDK）。下载地址：https://dotnet.microsoft.com/download

**注意 `RemoteToolFace.dll` 依赖 `SecureLink.dll`**，两个文件都必须存在，不能只拷贝一个。

## 代码在哪

`software-company/e_skill/RemoteToolFace/`

- `src/RemoteGate.cs` 三道闸
- `src/PairingSession.cs` 配对
- `src/Dispatch.cs` 分派（过闸后转给 runtime）
- `src/RemoteFaceClient.cs` 连本机 runtime 端点
- `src/ServerLoop.cs` 跨机监听
- `Cli/` 命令行（`rtf`）
- `SelfTest/` 自测（70 项）
- `NEXT-STEPS-HANDOFF.md` 交接与下一步

## 同机多实例：进入受控模式时给实例名（2026-12-16 改定）

**规则：同一台电脑上同时开多个 WB 实例（各自进受控模式）时，在**进入受控模式那一刻**给实例名 ——
`remote_control_mode{state:on,instance:<名字>}`；端点文件当场按名字建出来 `face-<名字>.sock`。
不给实例名 = 工具直接报错（不进受控）；退出受控 = 端点当场停掉。**

**WB 侧（v1.3.3.00 / 2026-12-16 起，已改）**：
- 启动时**不再预建**任何 `face.sock`；**不再固定在 HOME**；
- 进入受控模式那一刻才建，建在**实例自己的状态目录**下：
  `<实例配置目录>/state/remote-tool/face-<实例名>.sock`（同名 `.token` / `.xml` / `.audit.log`）
  —— 实例配置目录 = 该实例 `config.xml` 所在目录；
- 给的入口：`remote_control_mode{state:on,instance:<实例名>}`；**不给 instance ⇒ 工具直接报错、不进受控**；
- 退出受控（人按 ⌘ESC / Ctrl+ESC 或双 Esc）⇒ 端点当场停掉、文件删除；
- 启动参数 `--instance` / 环境变量 `WB_INSTANCE` 已撤（中间版本，别用）；
- 实例名里的分隔符等字符换成 `_`；整个名字是点（`.` / `..`）也换掉。

为什么不用「每个实例一个自己的 HOME」了（2026-12-16 上午口径，当天推翻）：
Windows 上 .NET 不认改过的 `HOME` / `USERPROFILE`，两个实例仍共用同一端点，后起的顶掉先起的。

**标准做法**
1. 让 WB 进受控模式时带实例名：`remote_control_mode{state:on,instance:wb-001}`
   （此时端点才出现；没进受控就还没有这个文件）
2. 把端点登记进名册 —— 只给名字即可，技能按新版规则自动找
   `<实例配置目录>/state/remote-tool/face-wb-001.sock`：
   `rtf attach wb-001`
   当前目录不是那个实例的配置目录时，把配置目录（`config.xml` 所在目录）当第二个参数：
   `rtf attach wb-001 <实例配置目录>`
   （也可以直接给端点文件路径：`rtf attach wb-001 <...>/state/remote-tool/face-wb-001.sock`）
3. 调用时指定目标：`rtf call <对端IP:端口> read path /etc/hosts --instance wb-001`
4. 看名册：`rtf instances` —— 每个名字应指向**不同**的 socket 路径。
5. 退出受控后端点文件会消失，名册条目保留，重进受控即恢复。

## 签名身份（v1.6.0 · 2026-12-17 · 一次配对，换网改名都认得）

- **为什么**：旧式只认「实例名 + 6 位配对码」，换了网络 / 系统把机器名改名（Mac 换热点后变成 `…-2`）就会回 `NOT_PAIRED 未配对节点`。现在身份由**长期钥匙**决定，机器名与 IP 只做标签。
- **钥匙在哪**：与状态文件同目录的 `signing.key`（`RTF_SIGNING_KEY` / `SLT_SIGNING_KEY` 可改）；Unix 权限 600。**私钥不出机**。身份号 = 公钥 PEM 的 SHA-256 前 16 位（`keyid`）。
- **配对**：`pair` 请求自动带公钥 + 签名（无需多敲命令）；服务端核对 `keyid == SHA-256(pubkey)[..16]` 并验签，通过后把钥匙记进该对端。**只需配对一次**。
- **以后每条请求**：自动签名（`KeyId / Timestamp / Nonce / Signature` → 待签原文见 `EnvelopeSigning.Canonical`）。服务端按 `keyid` 找对端 → 验签 → 时间窗 ±120 秒 → 防重放。
- **新的报错**：`BAD_SIGNATURE`（改过/签不对）· `STALE`（时间过期）· `REPLAY`（重放）· `BAD_KEY`（公钥与指纹不符）。`NOT_PAIRED` 现在指的是「这把钥匙没配过对」。
- **没签名的老请求仍按名字校验**（向后兼容）—— 四端都升级后可以去掉。
- **升级后要做的**：四端都换 v1.6.0 包；**老配对记录没有钥匙 → 要重新配对一次**（`rtf pair` 出短码 → 对端 `rtf call … pair <短码>`），之后就一劳永逸。
- **仍未做**：通道还是明文（签名只保「没被改、是它发的」，不保别人看不见）；加密排第二步。

## 会话加密（v1.7.0 · 2026-12-17）

- 通道现在**加密**：握手用长期钥匙签名（防中间人），会话密钥来自双方临时 ECDH(P-256)，之后每一帧用 AES-256-GCM 加密并带自增序号（重放会被拒）。
- **无需任何新命令** —— 照旧 `rtf call …` / `slt send …`；握手自动完成。
- 服务端兼容旧版：首帧是明文（老客户端）仍按老办法收；四端都升到 1.7.0 后全链路加密。
- 新报错：`E2E_PROTOCOL`（对端不支持加密）· `E2E_BAD_SIGNATURE` · `E2E_KEY_MISMATCH` · `E2E_REPLAY`。
- 升级注意：四端都要换 1.7.0 包（1.6.0 客户端连 1.7.0 服务端可以，但不可加密）；**先升级再重配**（或沿用 1.6.0 的钥匙记录即可，加密握手用同一把长期钥匙）。

