# RemoteToolFace — 如何测试

> 两层：单元自测（内存里跑）与隔离实测（真实 TCP + 真实 rtf + 多实例）。

## 一、单元自测（不联网、不碰正式状态）

```bash
cd software-company/e_skill/RemoteToolFace
dotnet run --project SelfTest/SelfTest.csproj -c Release
```

判据：末尾 --- PASS 55 · FAIL 0 ---

覆盖：配对与状态机、两道闸（身份/授权）、信封往返、实例身份（WB-AGENT 名 + 配对码）、一对多（对端名册、逐端授权、逐端统计）、runtime 失败回执原样带回、端点不可用时如实报错。

## 二、隔离实测：A 真控 B / C / D（五个基础工具）

单元自测跑的是内存里的假客户端；隔离实测跑的是真实 TCP + 真实 rtf 命令行 + 真实套接字端点。

隔离三件套（让三台互不相干）：

| 隔离项 | 环境变量 | 作用 |
|---|---|---|
| 每台一个 HOME | HOME=某目录 | 各自 ~/.agentruntime/remote-tool/face.sock 与 face.token 互不串 |
| 每台一个状态文件 | RTF_GATE_FILE=某目录/gate.xml | 各自的配对 / 闸门 / 统计 |
| 每台一个端口 | --port 19641/19642/19643 | 各自监听 |

步骤：

1. 起三台「受控模式已开」的运行时端点 —— 见第三节
2. 每台起服务：RTF_GATE_FILE=... HOME=... rtf.sh serve --no-ui --bind 127.0.0.1 --port 1964x
3. 每台配对并开闸：rtf pair → rtf accept 对端 短码 → rtf open --tools read,list,write,edit,exec
4. 控制端 A 逐台调五个基础工具：
   - rtf call 127.0.0.1:1964x read path 文件
   - rtf call 127.0.0.1:1964x list path 目录
   - rtf call 127.0.0.1:1964x write path 文件 content 文本
   - rtf call 127.0.0.1:1964x edit path 文件 oldText 旧 newText 新
   - rtf call 127.0.0.1:1964x exec command "echo ok; uname -s" --shell raw

判据：三台 × 五个工具全成功；写入的文件落在磁盘上、edit 改动生效；未授权工具被拒（TOOL_NOT_GRANTED）；未开闸被拒（GATE_CLOSED）；错实例名被拒（AGENT_MISMATCH）。

## 三、替身运行时端点（为什么、做什么）

为什么不能直接用真 runtime：受控模式唯一入口 remote_control_mode 会停掉本机模型 —— 正在跑会话的进程没法做测试。所以隔离里用「同报文形状的替身端点」代表「受控模式已开」的运行时；rtf 客户端 → 派发 → RemoteFaceClient → 端点这条链路全是真的。

替身要照原样实现的三件事：

1. 路径：HOME/.agentruntime/remote-tool/face.sock（Unix 域套接字）与 face.token（随机令牌，文件内容即令牌）
2. 帧：4 字节小端长度 + UTF-8 XML（一问一答，一条连接一条请求）
3. 报文：
   - 请求：request version="1" id source time token，内含 call（name + 参数）
   - 回执：response version="1" id ok time，内含 tool / source / arrivedAt / truncated / output，失败另带 error code

令牌校验：请求的 token 属性必须等于 face.token 内容，否则回 BAD_TOKEN。

替身只需实现五个基础工具：read（读文件）、list（列目录）、write（写文件）、edit（替换文本）、exec（/bin/sh -c 跑命令，输出 + exit=N）。

## 四、常见问题

| 现象 | 原因 | 对策 |
|---|---|---|
| FACE_UNAVAILABLE | 端点不存在 face.sock / face.token | 检查 HOME 是否指到有端点的那个目录 |
| GATE_CLOSED | 本机没开「受控模式」 | 真 runtime 需 remote_control_mode state=on；替身端点即视为已开 |
| TOOL_NOT_GRANTED | 这个对端没被授权该工具 | rtf open --tools ... [--peer 对端] |
| NOT_PAIRED | 这个对端不在名册里 | rtf accept 对端 短码 |
| AGENT_MISMATCH / BAD_CODE | 实例名或配对码不符 | 核对 rtf serve --agent X --code N |
| LOCAL_TURN_ACTIVE | 本地模型正在收尾当前轮 | 等一轮结束再调 |