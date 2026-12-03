# RemoteToolFace — 把本机的工具面开给经授权的远端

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

- **配对码有有效期**：默认 15 分钟，可 `--ttl` 调（1~60 分钟）。异步通道要留够往返时间；
- **短码走公告板而不是人传**：人来回传话太慢，写进文件让对方取回更可靠；
- **防火墙要放行**：被控端起服务时勾「专用网络」，否则连不进来；
- **先报参数后开模式**：顺序错了就死锁；
- **总开关默认关**：`rtf open` 不开，什么请求都拒。

## 版本

**v1.0.1（beta）** —— 尚未定型，接口与错误码可能变。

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
- `SelfTest/` 自测（40 项）
- `NEXT-STEPS-HANDOFF.md` 交接与下一步