using System.Diagnostics;
using System.Xml.Linq;
using RemoteToolFace;
using SecureLink;

var storePath = GateStore.DefaultPath();
var eventPath = SecureLink.EventStore.DefaultPathFor(storePath);
if (args.Length == 0) return Usage();

// 版本号从程序集元数据读（源头是 Cli.csproj 的 <Version>，只写那一处）
if (args[0] is "--version" or "-v" or "version")
{
    var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
    Console.WriteLine("rtf " + (v is null ? "(未知)" : v.ToString(3)));
    return 0;
}

var cmd = args[0].ToLowerInvariant();
var rest = args.Skip(1).ToArray();
var gate = GateStore.Load(storePath);

try
{
    switch (cmd)
    {
        case "ui":
        {
            // 窗口是独立进程：命令行跑完就退出，窗口要一直挂着显示状态。
            // 同目录找窗口程序（发布时一起放在 dist 里），找到就交给系统启动。
            var exe = OperatingSystem.IsWindows() ? "rtfui.exe" : "rtfui";
            var path = Path.Combine(AppContext.BaseDirectory, exe);
            if (!File.Exists(path))
            {
                Console.Error.WriteLine("找不到窗口程序: " + path);
                Console.Error.WriteLine("提示: 发布目录里应有 " + exe + "；源码树里请先 dotnet publish RemoteToolFace/Ui。");
                return 1;
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

            // 等几秒等心跳出现：后面的 serve 用这个判断窗口在不在，
            // 否则用户刚敲完 ui 立刻 serve 会撞到「还没写心跳」的窗口期。
            var beatSeen = false;
            for (var i = 0; i < 40; i++)
            {
                if (SecureLink.UiPresence.IsFresh(storePath, 10)) { beatSeen = true; break; }
                System.Threading.Thread.Sleep(100);
            }
            if (beatSeen) Console.WriteLine("已启动窗口: " + path);
            else
            {
                Console.WriteLine("已启动窗口（但 4 秒内未见心跳）: " + path);
                Console.WriteLine("若桌面上没看到窗口，可能是图形环境不可用或程序自身报错；请检查同目录 stderr 或直接运行 " + path);
            }
            return 0;
        }

        case "events":
        {
            var count = 20;
            for (var i = 0; i + 1 < rest.Length; i++)
                if (rest[i] == "--count" && int.TryParse(rest[i + 1], out var c) && c > 0) count = c;

            var list = SecureLink.EventStore.Recent(eventPath, count);
            Console.WriteLine("事件文件 : " + eventPath);
            Console.WriteLine("最近 " + list.Count + " 条（旧→新）：");
            Console.WriteLine();
            foreach (var e in list)
            {
                Console.WriteLine((e.Ok ? "✅ " : "❌ ") + e.At + "  " + e.Kind);
                if (!string.IsNullOrEmpty(e.Subject)) Console.WriteLine("     主体: " + e.Subject);
                if (!string.IsNullOrEmpty(e.Peer)) Console.WriteLine("     对端: " + e.Peer);
                if (!string.IsNullOrEmpty(e.Detail)) Console.WriteLine("     详情: " + e.Detail);
            }
            if (list.Count == 0) Console.WriteLine("(还没有任何事件)");
            return 0;
        }

        case "status":
        {
            // 2026-12-06 · OC 复盘 P0-4：分两栏。
            // 以前只打 [server] 那半边，控制端看不到「我连过谁」，
            // 新 session 只看到 Unpaired 就以为从没配过 —— 只能重新问主人。
            Console.WriteLine("状态文件 : " + storePath);
            Console.WriteLine();
            Console.WriteLine("──────── [server] 别人连我（gate.xml）────────");
            Console.WriteLine("状态     : " + gate.State);
            Console.WriteLine("已配对端 : " + (gate.PairedNodes.Length == 0 ? "(无)" : string.Join(" · ", gate.PairedNodes) + "（" + gate.PairedNodes.Length + " 个）"));
            foreach (var (node, calls, lastTool, lastOk, lastErr) in gate.PeerStats())
                Console.WriteLine("  · " + node + " —— 成功 " + calls + " 次"
                    + (lastTool is null ? " · 还没调用过" : " · 最近 " + lastTool + (lastOk ? " 成功" : " 失败 " + (lastErr ?? ""))));
            Console.WriteLine("已授权工具: " + gate.Grants);
            var ws = gate.WorkStatus();
            Console.WriteLine("最近对端 : " + (ws.PeerEndpoint ?? "(还没通信过)"));
            Console.WriteLine("最近通信 : " + (ws.LastSeenAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "(无)"));
            Console.WriteLine("最近工具 : " + (ws.LastTool ?? "(无)"));
            Console.WriteLine("最近结果 : " + (ws.LastTool is null ? "(无)" : (ws.LastOk ? "成功" : ("失败 " + (ws.LastErrorCode ?? "?")))));
            Console.WriteLine("成功次数 : " + ws.CallCount);
            Console.WriteLine();

            Console.WriteLine("──────── [client] 我连过谁（peers.xml）────────");
            var peers = PeersStore.Load(PeersStore.DefaultPath());
            if (peers.Peers.Length == 0)
            {
                Console.WriteLine("(还没有连过任何对端)");
            }
            else
            {
                foreach (var p in peers.Peers)
                {
                    Console.WriteLine("对端     : " + p.Endpoint + (string.IsNullOrEmpty(p.Name) || p.Name == p.Endpoint.Split(':')[0] ? "" : "（" + p.Name + "）"));
                    Console.WriteLine("  配对于 : " + (string.IsNullOrEmpty(p.PairedAt) ? "(未记录)" : p.PairedAt));
                    Console.WriteLine("  已授权 : " + (string.IsNullOrEmpty(p.Granted) ? "(未探询；用 rtf peers --probe 可问)" : p.Granted));
                    Console.WriteLine("  最近通信: " + (string.IsNullOrEmpty(p.LastSeen) ? "(无)" : p.LastSeen));
                    Console.WriteLine("  最近结果: " + (p.LastOk == "true" ? "成功" : (string.IsNullOrEmpty(p.LastError) ? "失败" : "失败 " + p.LastError)));
                }
            }
            Console.WriteLine();
            Console.WriteLine("说明: ① 两栏都落在状态文件与对端登记表里，wb reset 不会动它们 ——");
            Console.WriteLine("      连接只在对方撤销或主人明确要求时才应断开；");
            Console.WriteLine("      ② 登记表只记「我连过谁、成没成」，不含任何令牌 —— 拿到它也不能连上对端；");
            Console.WriteLine("      ③ 路径与命令的允许范围由 runtime 判定，本层不维护白名单。");
            return 0;
        }

        case "peers":
        {
            // 2026-12-06 · OC 复盘 P0-4：查对端登记表。
            // --probe 只发无副作用的探询，不执行任何工具（OC 交接 P0-2 的硬要求）。
            var path = PeersStore.DefaultPath();
            var snap = PeersStore.Load(path);
            Console.WriteLine("登记表文件 : " + path);

            var probe = Array.IndexOf(rest, "--probe") >= 0;
            if (probe)
            {
                Console.WriteLine("（探询模式：只问「在不在、什么平台」，不执行任何工具、不改闸门）");
                var changed = false;
                foreach (var p in snap.Peers)
                {
                    Console.Write("  探测 " + p.Endpoint + " ... ");
                    try
                    {
                        await using var link = await ServerLink.ConnectAsync(p.Endpoint, storePath);
                        await link.SendAsync(new MessageFrame(
                            Envelope.New(Envelope.Kinds.Ping, Environment.MachineName, "server", "").Serialize()));
                        var rep = await link.ReceiveAsync(TimeSpan.FromSeconds(5));
                        if (rep is null) { Console.WriteLine("无回包"); p.LastOk = "false"; p.LastError = "NO_REPLY"; changed = true; continue; }
                        var x = XElement.Parse(Envelope.Parse(rep.Text).Payload);
                        if (x.Name.LocalName != "Pong") { Console.WriteLine("回的不是 Pong"); continue; }
                        p.LastSeen = DateTimeOffset.Now.ToString("O");
                        p.LastOk = "true";
                        p.LastError = "";
                        // 2026-12-06 · 版本握手：把对端平台与版本记进登记表
                        var ag = (string?)x.Element("Agent");
                        if (!string.IsNullOrEmpty(ag)) p.Agent = ag;
                        var plat = (string?)x.Element("Platform");
                        var ver = (string?)x.Element("Version");
                        if (!string.IsNullOrEmpty(plat)) p.Platform = plat;
                        if (!string.IsNullOrEmpty(ver)) p.Version = ver;
                        var granted = (string?)x.Element("Granted");
                        if (!string.IsNullOrEmpty(granted)) p.Granted = granted;
                        changed = true;
                        Console.WriteLine("在线 · 平台 " + (string?)x.Element("Platform")
                            + " · 版本 " + (string?)x.Element("Version")
                            + " · 状态 " + (string?)x.Element("State")
                            + (string.IsNullOrEmpty(granted) ? " · 未授权清单（未配对）" : " · 已授权 " + granted));
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("不可达（" + ex.Message + "）");
                        p.LastSeen = DateTimeOffset.Now.ToString("O");
                        p.LastOk = "false";
                        p.LastError = "UNREACHABLE";
                        changed = true;
                    }
                }
                if (changed) PeersStore.Save(path, snap);
                Console.WriteLine();
            }
            if (snap.Peers.Length == 0)
            {
                Console.WriteLine("(还没有连过任何对端)");
                return 0;
            }
            foreach (var p in snap.Peers)
            {
                Console.WriteLine();
                Console.WriteLine("对端     : " + p.Endpoint);
                Console.WriteLine("  名称   : " + (string.IsNullOrEmpty(p.Name) ? "(无)" : p.Name));
                Console.WriteLine("  配对于 : " + (string.IsNullOrEmpty(p.PairedAt) ? "(未记录)" : p.PairedAt));
                Console.WriteLine("  已授权 : " + (string.IsNullOrEmpty(p.Granted) ? "(未探询)" : p.Granted));
                Console.WriteLine("  协议   : " + (string.IsNullOrEmpty(p.Protocol) ? "1" : p.Protocol));
                Console.WriteLine("  最近通信: " + (string.IsNullOrEmpty(p.LastSeen) ? "(无)" : p.LastSeen));
                Console.WriteLine("  最近结果: " + (p.LastOk == "true" ? "成功" : (string.IsNullOrEmpty(p.LastError) ? "失败" : "失败 " + p.LastError)));
            }
            Console.WriteLine();
            Console.WriteLine("提示: 登记表只记「我连过谁、成没成」，不含令牌 —— 拿到它也不能连上对端。");
            Console.WriteLine("      要探对端是否还活着，用 ping 信封（无副作用，不执行任何工具）。");
            return 0;
        }

        case "pair":
        {
            var ttl = PairingSession.DefaultTtl;
            for (var i = 0; i + 1 < rest.Length; i++)
            {
                if (rest[i] != "--ttl") continue;
                if (!int.TryParse(rest[i + 1], out var minutes) || minutes <= 0 || minutes > 60)
                {
                    Console.Error.WriteLine("--ttl 要求 1~60 分钟");
                    return 2;
                }
                ttl = TimeSpan.FromMinutes(minutes);
            }

            var s = gate.BeginPairing(ttl);
            GateStore.Save(storePath, gate);
            SecureLink.EventStore.Append(eventPath, SecureLink.EventKinds.PairCodeIssued,
                subject: "rtf pair", detail: "短码有效期 " + ttl.TotalMinutes.ToString("0") + " 分钟");
            Console.WriteLine("=== 配对短码 ===");
            Console.WriteLine("  短码: " + s.Code);
            Console.WriteLine("  有效期至: " + s.ExpiresAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
                              + "（自本机生成起 " + ttl.TotalMinutes.ToString("0") + " 分钟）");
            Console.WriteLine("  状态: 等待配对 —— 此刻任何工具面调用一律拒绝");
            Console.WriteLine("  提交: rtf accept 对端标识 短码");
            return 0;
        }

        case "accept":
        {
            if (rest.Length < 2)
            {
                Console.Error.WriteLine("用法: rtf accept <对端标识> <短码>");
                return 2;
            }
            var r = gate.AcceptCode(rest[0], rest[1]);
            GateStore.Save(storePath, gate);
            Console.WriteLine("结果: " + r + "  · 当前状态: " + gate.State);
            return r == PairingResult.Accepted ? 0 : 1;
        }

        case "open":
        {
            var tools = new List<string>();
            var all = false;
            for (var i = 0; i < rest.Length; i++)
            {
                if (rest[i] == "--all") { all = true; continue; }
                if (rest[i] != "--tools") continue;
                if (i + 1 >= rest.Length)
                {
                    Console.Error.WriteLine("--tools 后面要跟工具名清单，例如 --tools read,list,exec");
                    return 2;
                }
                foreach (var t in rest[i + 1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    tools.Add(t);
            }

            if (all) tools.AddRange(WellKnownTools.ExposedByRuntime);
            if (tools.Count == 0)
            {
                Console.Error.WriteLine("要给授权：rtf open --tools read,list,exec   或   rtf open --all");
                Console.Error.WriteLine("远端能用的工具（runtime 外露清单）:");
                Console.Error.WriteLine("  " + string.Join(" · ", WellKnownTools.ExposedByRuntime));
                return 2;
            }

            string? openPeer = null;
            for (var i = 0; i + 1 < rest.Length; i++)
                if (rest[i] == "--peer") openPeer = rest[i + 1];

            var grant = new ToolGrant(tools);
            gate.Open(grant, openPeer);
            GateStore.Save(storePath, gate);
            SecureLink.EventStore.Append(eventPath, SecureLink.EventKinds.GateOpened,
                subject: "rtf open", detail: "已授权工具: " + grant + (openPeer is null ? "" : " · 对端 " + openPeer));
            Console.WriteLine(openPeer is null ? "已打开（全部已配对端）" : "已打开 · 对端 " + openPeer);
            Console.WriteLine("已授权工具: " + grant);
            return 0;
        }

        case "close":
        {
            string? closePeer = null;
            for (var i = 0; i + 1 < rest.Length; i++)
                if (rest[i] == "--peer") closePeer = rest[i + 1];
            gate.Close(closePeer);
            GateStore.Save(storePath, gate);
            SecureLink.EventStore.Append(eventPath, SecureLink.EventKinds.GateClosed,
                subject: "rtf close", detail: "状态 " + gate.State);
            Console.WriteLine("已关闭 · 状态: " + gate.State + "（新请求一律拒绝；在途请求按协议跑完再停）");
            return 0;
        }

        case "revoke":
        {
            string? revokePeer = null;
            for (var i = 0; i + 1 < rest.Length; i++)
                if (rest[i] == "--peer") revokePeer = rest[i + 1];
            gate.Revoke(revokePeer);
            GateStore.Save(storePath, gate);
            SecureLink.EventStore.Append(eventPath, SecureLink.EventKinds.GateRevoked,
                subject: "rtf revoke", detail: "已撤销配对与授权");
            Console.WriteLine("已撤销 · 状态: " + gate.State + "（配对记忆已清空）");
            return 0;
        }

        case "read":
        {
            if (rest.Length < 1)
            {
                Console.Error.WriteLine("用法: rtf read <路径> [偏移] [上限]");
                return 2;
            }
            if (gate.PairedNodes.Length == 0)
            {
                Console.Error.WriteLine("尚未配对，无法走运行时执行。先 rtf pair 与 rtf accept 完成配对。");
                return 2;
            }

            var readCall = new XElement("call",
                new XElement("name", "read"),
                new XElement("path", rest[0]));
            if (rest.Length > 1) readCall.Add(new XElement("offset", rest[1]));
            if (rest.Length > 2) readCall.Add(new XElement("limit", rest[2]));

            var readEnv = Envelope.New(Envelope.Kinds.Request, gate.PairedNode, "self", readCall.ToString());
            var outEnv = await Dispatch.HandleAsync(readEnv, storePath, null, ct: CancellationToken.None);
            Console.WriteLine(outEnv.Payload);
            return outEnv.Payload.Contains("Error") ? 1 : 0;
        }

        case "serve":
        {
            var port = 8787;
            var bind = "any";
            for (var i = 0; i + 1 < rest.Length; i++)
            {
                if (rest[i] == "--port" && int.TryParse(rest[i + 1], out var p)) port = p;
                if (rest[i] == "--bind") bind = rest[i + 1];
            }
            // 单实例锁：已有 serve 在跑时拒绝再起 —— 一份技能只开一个程序实例；
            // 多个 WB 共存走 rtf attach（把各自的端点接进名册）+ call --instance。
            if (!string.IsNullOrEmpty(gate.Serving().At))
            {
                Console.Error.WriteLine("[rtf serve] 已有 serve 在运行（" + gate.Serving().At + "）—— 一份技能只开一个实例。");
                Console.Error.WriteLine("[rtf serve] 多个 WB 共存：rtf attach <实例名> [实例配置目录]，调用时加 --instance <实例名>");
                return 4;
            }

            string? instanceAgent = null, instanceCode = null;
            for (var i = 0; i + 1 < rest.Length; i++)
            {
                if (rest[i] == "--agent") instanceAgent = rest[i + 1];
                if (rest[i] == "--code") instanceCode = rest[i + 1];
            }

            // ── 第 0 步硬闸门：窗口没开就不许起服务 ──
            // 用 --no-ui 显式跳过会留痕；没有它，桌面上就看不见 —— 控 002 那次的教训。
            var noUi = Array.IndexOf(rest, "--no-ui") >= 0;
            if (!SecureLink.UiPresence.IsFresh(storePath))
            {
                if (!noUi)
                {
                    Console.Error.WriteLine("[rtf serve] 窗口没在跑 —— 拒绝起服务。");
                    Console.Error.WriteLine("[rtf serve] 先开窗口：rtf ui");
                    Console.Error.WriteLine("[rtf serve] 确实要无窗口起服务：加 --no-ui（会被记入事件）");
                    SecureLink.EventStore.Append(eventPath, SecureLink.EventKinds.UiGateBlocked,
                        subject: "rtf serve", detail: "窗口不在，拒绝起服务");
                    return 3;
                }
                Console.WriteLine("[rtf serve] [警告] 无窗口运行（--no-ui）—— 这次操作桌面看不到，事后请查事件记录。");
                SecureLink.EventStore.Append(eventPath, SecureLink.EventKinds.UiGateBypassed,
                    subject: "rtf serve", detail: "--no-ui 显式跳过窗口闸门");
            }

            Console.WriteLine("[serve] 状态文件: " + storePath);
            Console.WriteLine("[serve] 绑定: " + bind + "（建议填局域网 IP 而不是 any，暴露面更小）");
            if (!string.IsNullOrEmpty(instanceAgent))
            {
                instanceCode ??= new PairingSession().Code;
                gate.SetIdentity(instanceAgent!, instanceCode);
                Console.WriteLine("[serve] 实例名: " + instanceAgent + " · 配对码: " + instanceCode);
            }
            gate.MarkServing(bind + ":" + port);
            GateStore.Save(storePath, gate);
            SecureLink.EventStore.Append(eventPath, SecureLink.EventKinds.ServeStarted,
                subject: "rtf serve", peer: bind + ":" + port);
            var loop = new ServerLoop(storePath);
            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
            try { await loop.RunAsync(bind, port, cts.Token); }
            finally
            {
                var g2 = GateStore.Load(storePath);
                g2.ClearServing();
                GateStore.Save(storePath, g2);
                SecureLink.EventStore.Append(eventPath, SecureLink.EventKinds.ServeStopped,
                    subject: "rtf serve", peer: bind + ":" + port);
            }
            return 0;
        }

        case "put":
        {
            // 2026-12-06 · OC 复盘 P0-5：把本地文件写到远端。
            // 内容从本地文件逐字读，XML 转义由程序自己负责 —— 不再靠 exec + PowerShell heredoc。
            // 复用下面 call 的整段发送/回执逻辑（goto case），不写第二份。
            if (rest.Length < 3)
            {
                Console.Error.WriteLine("用法: rtf put <host:port> <本地文件> <远端路径>");
                Console.Error.WriteLine("例:   rtf put 192.168.101.6:8787 ./index.html E:\\skills\\demo-site\\index.html");
                return 2;
            }
            string content;
            try { content = File.ReadAllText(rest[1]); }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[rtf put] 读本地文件失败: " + rest[1] + " — " + ex.Message);
                return 2;
            }
            rest = new[] { rest[0], "write", "path", rest[2], "content", content };
            goto case "call";
        }

        case "call":
        {
            if (rest.Length < 2)
            {
                Console.Error.WriteLine("用法: rtf call <host:port> pair <短码>");
                Console.Error.WriteLine("      rtf call <host:port> <工具名> [参数名 参数值]...");
                Console.Error.WriteLine("例:   rtf call 192.168.2.110:8787 read path /etc/hosts");
                Console.Error.WriteLine("      rtf call 192.168.2.110:8787 exec command \"uname -s\"");
                Console.Error.WriteLine("      rtf call 192.168.2.110:8787 web_fetch url https://example.com");
                return 2;
            }

            var endpoint = rest[0];
            var from = Environment.MachineName;
            var callSw = System.Diagnostics.Stopwatch.StartNew();
            string? wantAgent = null, wantCode = null, wantInstance = null, asName = null;

            // 2026-12-06 · OC 复盘 P0-2：输出由 CLI 自己负责截断，调用方不再需要 | head / ; echo 判成败。
            // 2026-12-06 · OC 复盘 P0-3：--request / --command-file 让含 $ | " < > 与中文路径的命令
            // 不必再穿过两层 shell 引号 —— 从文件逐字读，零转义。
            var summary = false;
            var xmlOnly = false;
            var maxChars = 4000;
            string? requestFile = null;
            string? commandFile = null;
            // 2026-12-06 · OC 复盘 8.2： --shell 指定远端用哪种 shell 解释命令。
            // auto = 按登记表里记的平台自动选（Windows→powershell，其它→sh）。
            var shellMode = "auto";
            var kept = new List<string> { rest[0] };
            for (var i = 1; i < rest.Length; i++)
            {
                if (rest[i] == "--summary") { summary = true; continue; }
                if (rest[i] == "--xml") { xmlOnly = true; continue; }
                if (rest[i] == "--max-chars" && i + 1 < rest.Length && int.TryParse(rest[i + 1], out var mc) && mc > 0)
                { maxChars = mc; i++; continue; }
                if (rest[i] == "--request" && i + 1 < rest.Length) { requestFile = rest[i + 1]; i++; continue; }
                if (rest[i] == "--shell" && i + 1 < rest.Length) { shellMode = rest[i + 1].ToLowerInvariant(); i++; continue; }
                if (rest[i] == "--command-file" && i + 1 < rest.Length) { commandFile = rest[i + 1]; i++; continue; }
                if (rest[i] == "--agent" && i + 1 < rest.Length) { wantAgent = rest[i + 1]; i++; continue; }
                if (rest[i] == "--code" && i + 1 < rest.Length) { wantCode = rest[i + 1]; i++; continue; }
                if (rest[i] == "--instance" && i + 1 < rest.Length) { wantInstance = rest[i + 1]; i++; continue; }
                if (rest[i] == "--as" && i + 1 < rest.Length) { asName = rest[i + 1]; i++; continue; }
                kept.Add(rest[i]);
            }
            rest = kept.ToArray();
            // --as：自报姓名。同一台机器上两个控制端机器名相同（A、B 同处一室时），
            // 受控端会把它们认成同一个对端 —— 配对与授权就分不开谁是谁。
            if (asName is not null) from = asName;
            var action = rest.Length >= 2 ? rest[1].ToLowerInvariant() : "";

            ILink link;
            try { link = await ServerLink.ConnectAsync(endpoint, storePath); }
            catch (Exception ex)
            {
                Console.Error.WriteLine("连不上 " + endpoint + ": " + ex.Message);
                // 2026-12-06 · P0-4：连不上也要记 —— 「上次为什么失败」正是这张表要回答的。
                // 只在连上之后才记，等于把最常见的一类失败（对端没开、IP 变了）漏掉。
                try
                {
                    var pp = PeersStore.DefaultPath();
                    var old = PeersStore.Load(pp).Peers
                        .FirstOrDefault(p => string.Equals(p.Endpoint, endpoint, StringComparison.Ordinal));
                    PeersStore.Upsert(pp, new RemoteToolFace.PeerRecord
                    {
                        Endpoint = endpoint,
                        Id = old?.Id ?? endpoint.Split(':')[0],
                        Name = old?.Name ?? endpoint.Split(':')[0],
                        PairedAt = old?.PairedAt ?? "",
                        Granted = old?.Granted ?? "",
                        LastSeen = DateTimeOffset.Now.ToString("O"),
                        LastOk = "false",
                        LastError = "UNREACHABLE",
                    });
                }
                catch { }
                return 1;
            }

            Envelope outgoing;
            if (action == "pair")
            {
                if (rest.Length < 3) { Console.Error.WriteLine("用法: rtf call <host:port> pair <短码>"); return 2; }
                outgoing = Envelope.New(Envelope.Kinds.Pair, from, "server", rest[2]);
            }
            else
            {
                XElement call;
                if (requestFile is not null)
                {
                    // --request：整条 <call> 从文件逐字读。含 $ | " < > 与中文路径的命令，
                    // 从写文件那一刻就定型，穿过本地 shell 与远端 shell 都不会被吃掉。
                    try { call = XElement.Parse(File.ReadAllText(requestFile)); }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("[rtf call] 读请求文件失败: " + requestFile + " — " + ex.Message);
                        return 2;
                    }
                    if (call.Name.LocalName != "call")
                    {
                        Console.Error.WriteLine("[rtf call] 请求文件的根元素必须是 <call>，实际是 <" + call.Name.LocalName + ">");
                        return 2;
                    }
                }
                else
                {
                    call = new XElement("call", new XElement("name", action));
                    for (var i = 2; i + 1 < rest.Length; i += 2)
                    {
                        var key = rest[i];
                        if (key.StartsWith("--", StringComparison.Ordinal)) key = key.Substring(2);
                        call.Add(new XElement(key, rest[i + 1]));
                    }
                }

                // --command-file：命令正文逐字从文件读，覆盖/补上 <command>
                if (commandFile is not null)
                {
                    try { call.SetElementValue("command", File.ReadAllText(commandFile)); }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("[rtf call] 读命令文件失败: " + commandFile + " — " + ex.Message);
                        return 2;
                    }
                }

                // 2026-12-06 · OC 复盘 8.2：exec 的命令按 --shell 包装。
                // Windows 走 PowerShell -EncodedCommand：命令原文 base64 送过去，
                // 引号/竖线/$ 一个都不会被远端 shell 吃 —— 002 那场 44 次 cmd /c 折腾的正解。
                if ((string?)call.Element("name") == "exec" && call.Element("command") is { } cmdEl)
                {
                    var raw = cmdEl.Value;
                    var target = shellMode;
                    if (target == "auto")
                    {
                        var rec = PeersStore.Load(PeersStore.DefaultPath()).Peers
                            .FirstOrDefault(p => string.Equals(p.Endpoint, endpoint, StringComparison.Ordinal));
                        var plat = rec?.Platform ?? "";
                        target = plat == "windows" ? "powershell"
                            : (plat == "macos" || plat == "linux") ? "sh"
                            : "raw";
                        if (target == "raw")
                        {
                            Console.Error.WriteLine("[rtf call] 不知道对端平台，命令按原样发送。");
                            Console.Error.WriteLine("[rtf call] 先跑一次 rtf peers --probe 记下平台，或显式加 --shell powershell|cmd|sh。");
                        }
                    }
                    if (target == "powershell")
                    {
                        var b64 = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(raw));
                        cmdEl.Value = "powershell -NoProfile -EncodedCommand " + b64;
                    }
                    else if (target == "cmd") cmdEl.Value = "cmd /c " + raw;
                    else if (target == "sh") cmdEl.Value = "sh -c '" + raw.Replace("'", "'\\''") + "'";
                    else if (target != "raw")
                    {
                        Console.Error.WriteLine("[rtf call] --shell 只认 auto|powershell|cmd|sh|raw，收到: " + shellMode);
                        return 2;
                    }
                }

                outgoing = Envelope.New(Envelope.Kinds.Request, from, "server", call.ToString());
            }

            if (wantAgent is not null) { outgoing.Agent = wantAgent; outgoing.Code = wantCode ?? ""; }
            if (wantInstance is not null) outgoing.Instance = wantInstance;

            // 长期钥匙：每条请求都签名（身份 = 公钥指纹，机器名 / IP 不再参与认人）。
            // 配对时把公钥一起交出去，供对方以后验签。
            using (var signingKey = EnvelopeSigning.LoadLocalKey(storePath))
            {
                if (action == "pair")
                {
                    outgoing.KeyId = signingKey.KeyId;
                    outgoing.PubKey = signingKey.PublicKeyPem;
                }
                EnvelopeSigning.Sign(outgoing, signingKey);
            }
            await link.SendAsync(new MessageFrame(outgoing.Serialize()));
            var reply = await link.ReceiveAsync(TimeSpan.FromSeconds(60));
            if (reply is null) { Console.Error.WriteLine("60 秒内没有回包"); return 1; }

            var env = Envelope.Parse(reply.Text);

            // 2026-12-06 · OC 复盘 P0-2：按错误类给退出码，远端失败就是非 0，不靠文本猜。
            var code = "";
            try
            {
                var root = XElement.Parse(env.Payload);
                code = (string?)root.Element("Error")?.Attribute("code") ?? "";
            }
            catch { }

            var rc = code switch
            {
                "GATE_CLOSED" => 10,
                "NOT_PAIRED" => 11,
                "TOOL_NOT_GRANTED" => 12,
                "INVALID_ARGS" => 13,
                "TOOL_FAILED" => 14,
                "SCOPE_DENIED" => 15,
                "BAD_TOKEN" => 16,
                "POLICY_DENIED" => 17,
                "TOOL_NOT_EXPOSED" => 18,
                "AGENT_MISMATCH" => 19,
                "BAD_CODE" => 20,
                "" => env.Payload.Contains("<Error") ? 1 : 0,
                _ => 1,
            };

            // 2026-12-06 · OC 复盘 P0-4：每次调用都记一笔到对端登记表。
            // 新 session 醒来用 rtf peers 一眼认出「我连过谁、对方给了什么、成没成」，
            // 不用再靠 memory 里手写的地址续连。
            try
            {
                var peersPath = PeersStore.DefaultPath();
                var existing = PeersStore.Load(peersPath).Peers
                    .FirstOrDefault(p => string.Equals(p.Endpoint, endpoint, StringComparison.Ordinal));
                var peerOk = rc == 0;
                PeersStore.Upsert(peersPath, new PeerRecord
                {
                    Endpoint = endpoint,
                    Id = existing?.Id ?? endpoint.Split(':')[0],
                    Name = existing?.Name ?? endpoint.Split(':')[0],
                    PairedAt = (action == "pair" && peerOk)
                        ? DateTimeOffset.Now.ToString("O")
                        : (existing?.PairedAt ?? ""),
                    LastSeen = DateTimeOffset.Now.ToString("O"),
                    LastOk = peerOk ? "true" : "false",
                    LastError = peerOk ? "" : (code == "" ? "rc=" + rc : code),
                });
            }
            catch
            {
                // 登记表只是便利信息，写不进去绝不挡调用本身 ——
                // 凭它也不能连上对端（没有令牌），丢了只是下次要重新问一遍。
            }

            // 2026-12-06 · OC 复盘 P2：每次调用记一条流水（谁/哪个工具/多久/成没成）
            callSw.Stop();
            try
            {
                CallLog.Append(CallLog.DefaultPath(), new CallRecord
                {
                    At = DateTimeOffset.Now.ToString("O"),
                    Peer = endpoint,
                    Tool = action,
                    ElapsedMs = callSw.ElapsedMilliseconds,
                    Ok = rc == 0 ? "true" : "false",
                    Code = code,
                });
            }
            catch { }

            if (xmlOnly) { Console.WriteLine(env.Payload); return rc; }

            if (summary)
            {
                Console.WriteLine("ok=" + (rc == 0 ? "true" : "false")
                    + " code=" + (code == "" ? "-" : code)
                    + " rc=" + rc + " chars=" + env.Payload.Length);
                return rc;
            }

            var shown = env.Payload;
            if (shown.Length > maxChars)
            {
                shown = shown[..maxChars];
                Console.Error.WriteLine("[rtf call] 输出已截断到 " + maxChars + " 字符（原 " + env.Payload.Length + "）；要看全请加 --max-chars N。");
                Console.Error.WriteLine("[rtf call] 不要用 | head 判断成败 —— 那样退出码会变成 head 的 0。");
            }
            Console.WriteLine(shown);
            return rc;
        }

        case "batch":
        {
            // 2026-12-06 · OC 复盘 P1-8.1：一次本地 exec 发 N 条调用。
            // 动机：002 那场 session 64 次调用 = 64 次本地 exec，turn 数白烧一半。
            // 语义不变：runtime 仍逐条执行（收一条执行一条），失败不影响后续条目。
            // 用法：rtf batch <host:port> --file <calls.xml> [--summary]
            if (rest.Length < 3)
            {
                Console.Error.WriteLine("用法: rtf batch <host:port> --file <calls.xml> [--summary]");
                return 2;
            }
            var batchEndpoint = rest[0];
            string? callsFile = null;
            var batchSummary = false;
            string? batchAgent = null, batchCode = null, batchAs = null;
            for (var i = 1; i < rest.Length; i++)
            {
                if (rest[i] == "--file" && i + 1 < rest.Length) { callsFile = rest[i + 1]; i++; continue; }
                if (rest[i] == "--summary") { batchSummary = true; continue; }
                if (rest[i] == "--agent" && i + 1 < rest.Length) { batchAgent = rest[i + 1]; i++; continue; }
                if (rest[i] == "--code" && i + 1 < rest.Length) { batchCode = rest[i + 1]; i++; continue; }
                if (rest[i] == "--as" && i + 1 < rest.Length) { batchAs = rest[i + 1]; i++; continue; }
            }
            if (callsFile is null) { Console.Error.WriteLine("用法: rtf batch <host:port> --file <calls.xml> [--summary]"); return 2; }

            XElement batchRoot;
            try { batchRoot = XElement.Parse(File.ReadAllText(callsFile)); }
            catch (Exception ex) { Console.Error.WriteLine("[rtf batch] 读调用文件失败: " + ex.Message); return 2; }
            var calls = batchRoot.Name.LocalName == "call" ? new[] { batchRoot } : batchRoot.Elements("call").ToArray();
            if (calls.Length == 0) { Console.Error.WriteLine("[rtf batch] 文件里没有 <call> 元素"); return 2; }

            var anyFail = false;
            var results = new XElement("BatchResults", new XAttribute("count", calls.Length));
            for (var i = 0; i < calls.Length; i++)
            {
                var call = calls[i];
                var tool = (string?)call.Element("name") ?? "?";
                var item = new XElement("Result", new XAttribute("index", i + 1), new XAttribute("tool", tool));
                try
                {
                    await using var link = await ServerLink.ConnectAsync(batchEndpoint, storePath);
                    var env = Envelope.New(Envelope.Kinds.Request, batchAs ?? Environment.MachineName, "server", call.ToString());
                    if (batchAgent is not null) { env.Agent = batchAgent; env.Code = batchCode ?? ""; }
                    using (var bk = EnvelopeSigning.LoadLocalKey(storePath)) EnvelopeSigning.Sign(env, bk);
                    await link.SendAsync(new MessageFrame(env.Serialize()));
                    var rep = await link.ReceiveAsync(TimeSpan.FromSeconds(60));
                    if (rep is null) { item.SetAttributeValue("ok", "false"); item.SetAttributeValue("code", "NO_REPLY"); anyFail = true; }
                    else
                    {
                        var text = Envelope.Parse(rep.Text).Payload;
                        var code = "";
                        try { code = (string?)XElement.Parse(text).Element("Error")?.Attribute("code") ?? ""; } catch { }
                        var ok = code == "";
                        if (!ok) anyFail = true;
                        item.SetAttributeValue("ok", ok ? "true" : "false");
                        if (!ok) item.SetAttributeValue("code", code);
                        item.Add(new XElement("Output", text.Length > 4000 ? text[..4000] : text));
                    }
                }
                catch (Exception ex)
                {
                    anyFail = true;
                    item.SetAttributeValue("ok", "false");
                    item.SetAttributeValue("code", "UNREACHABLE");
                    item.Add(new XElement("Output", ex.Message));
                }
                results.Add(item);
                if (batchSummary)
                    Console.WriteLine("[" + (i + 1) + "/" + calls.Length + "] " + tool
                        + " → " + ((string?)item.Attribute("ok") == "true" ? "成功" : "失败 " + ((string?)item.Attribute("code") ?? "")));
            }
            if (!batchSummary) Console.WriteLine(results.ToString());
            Console.WriteLine("共 " + calls.Length + " 条，" + (anyFail ? "有失败" : "全部成功") + "。");
            return anyFail ? 1 : 0;
        }

        case "calls":
        {
            // 2026-12-06 · OC 复盘 P2：最近调用流水
            var n = 10;
            for (var i = 0; i < rest.Length; i++)
                if (rest[i] == "--count" && i + 1 < rest.Length && int.TryParse(rest[i + 1], out var c) && c > 0) n = c;
            var logPath = CallLog.DefaultPath();
            Console.WriteLine("日志文件 : " + logPath);
            var recent = CallLog.Recent(logPath, n);
            if (recent.Count == 0) { Console.WriteLine("(还没有调用记录)"); return 0; }
            Console.WriteLine("最近 " + recent.Count + " 条（旧→新）：");
            foreach (var cr in recent)
                Console.WriteLine("  " + cr.At + "  " + cr.Peer + "  " + cr.Tool + "  " + cr.ElapsedMs + "ms  " + (cr.Ok == "true" ? "成功" : "失败 " + cr.Code));
            return 0;
        }

        case "tools":
        {
            Console.WriteLine("WB 的全部工具:");
            foreach (var t in WellKnownTools.All) Console.WriteLine("  " + t);
            Console.WriteLine();
            Console.WriteLine("runtime 对外露的（远端能调用）:");
            foreach (var t in WellKnownTools.ExposedByRuntime) Console.WriteLine("  " + t);
            Console.WriteLine();
            Console.WriteLine("不外露的（远端调用会被拒 TOOL_NOT_EXPOSED）:");
            foreach (var t in WellKnownTools.All.Except(WellKnownTools.ExposedByRuntime)) Console.WriteLine("  " + t);
            return 0;
        }

        case "attach":
        {
            // 把本机一个 WB 实例接进这份技能：名字 → 它自己的运行时端点。
            // 只给名字时自动找「带这个名字的端点」（face-<名字>.sock / <名字>/face.sock / <名字>.sock）
            // —— 同机多实例各有各的端点文件，才不撞。
            if (rest.Length < 1)
            {
                Console.Error.WriteLine("用法: rtf attach <实例名> [face.sock 路径] [--token face.token 路径]");
                return 2;
            }
            var iname = rest[0];
            string? tok = null;
            string? explicitSock = null;
            for (var i = 1; i < rest.Length; i++)
            {
                if (rest[i] == "--token" && i + 1 < rest.Length) { tok = rest[i + 1]; i++; continue; }
                if (explicitSock is null && !rest[i].StartsWith("--")) explicitSock = rest[i];
            }

            string? sock = explicitSock;
            string? dirHint = null;

            // 第二个参数既可以是端点文件本身，也可以是「实例配置目录 / state 目录 / remote-tool 目录」。
            if (sock is not null && (Directory.Exists(sock) || !sock.EndsWith(".sock", StringComparison.OrdinalIgnoreCase)))
            {
                dirHint = sock;
                sock = null;
            }

            if (sock is null)
            {
                sock = LocalEndpointLocator.FindExistingSocket(iname, dirHint, out var tried);
                if (sock is null)
                {
                    Console.Error.WriteLine("没找到名为 " + iname + " 的本机端点（找过：" + string.Join(" · ", tried) + "）。");
                    Console.Error.WriteLine("新版 WB（1.3.3.00 起）的端点只在进入受控模式那一刻建，退出受控即删：");
                    Console.Error.WriteLine("  remote_control_mode{state:on,instance:" + iname + "}");
                    Console.Error.WriteLine("它建在 <实例配置目录>/state/remote-tool/face-" + LocalEndpointLocator.SafeName(iname) + ".sock。");
                    Console.Error.WriteLine("端点不在当前目录时，把那个实例的配置目录（config.xml 所在目录）当第二个参数给出：");
                    Console.Error.WriteLine("  rtf attach " + iname + " <实例配置目录>");
                    return 2;
                }
                Console.WriteLine("自动找到端点: " + sock);
            }
            else if (!File.Exists(sock))
            {
                Console.Error.WriteLine("端点不存在: " + sock + "（先让这个 WB 进入受控模式：remote_control_mode{state:on,instance:" + iname + "}）");
                return 2;
            }
            var inst = InstanceRegistry.Attach(storePath, iname, sock, tok, Environment.MachineName);
            Console.WriteLine("已接入实例 " + inst.Name + " → " + inst.SocketPath);
            return 0;
        }

        case "detach":
        {
            if (rest.Length < 1) { Console.Error.WriteLine("用法: rtf detach <实例名>"); return 2; }
            var ok = InstanceRegistry.Detach(storePath, rest[0]);
            Console.WriteLine(ok ? "已移除实例 " + rest[0] : "名册里没有实例 " + rest[0]);
            return ok ? 0 : 1;
        }

        case "instances":
        {
            var snap = InstanceRegistry.Load(storePath);
            Console.WriteLine("实例名册: " + InstanceRegistry.PathForState(storePath));
            if (snap.Instances.Length == 0)
            {
                Console.WriteLine("（还没有接入任何 WB 实例；用 rtf attach <实例名> [实例配置目录]）");
                return 0;
            }
            foreach (var it in snap.Instances)
                Console.WriteLine("  · " + it.Name + " → " + it.SocketPath + (File.Exists(it.SocketPath) ? "" : "（端点不在了）"));
            return 0;
        }

        case "help":
        default:
            return Usage();
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine("失败: " + ex.Message);
    return 1;
}

static int Usage()
{
    Console.WriteLine("rtf —— 远程工具面接管管理器");
    Console.WriteLine();
    Console.WriteLine("本机管理：");
    Console.WriteLine("  rtf ui                              打开独立窗口（显示状态与最近动作）");
    Console.WriteLine();
    Console.WriteLine("  rtf status                          看状态（[server] 别人连我 / [client] 我连过谁）");
    Console.WriteLine("  rtf peers                           列出我连过的对端与最近结果（peers.xml）");
    Console.WriteLine("  rtf pair [--ttl 分钟]               生成配对短码（默认 15 分钟）");
    Console.WriteLine("  rtf accept <对端> <短码>            回送对方给的短码");
    Console.WriteLine("  rtf open --tools read,list,exec     打开并授权这些工具（或 --all）");
    Console.WriteLine("  rtf close                           关闭（新请求一律拒绝）");
    Console.WriteLine("  rtf revoke                          撤销配对");
    Console.WriteLine("  rtf tools                           列出 WB 全部工具与外露清单");
    Console.WriteLine("  rtf read <路径> [偏移] [上限]       本机经 runtime 试读一次");
    Console.WriteLine("  rtf attach <实例名> [配置目录或端点路径]  把本机 WB 实例接进名册");
    Console.WriteLine("     新版 WB 端点 = <实例配置目录>/state/remote-tool/face-<实例名>.sock");
    Console.WriteLine("     只在 remote_control_mode{state:on,instance:<实例名>} 进入受控时建，退出受控即删");
    Console.WriteLine("  rtf instances                       看已接入的实例名册");
    Console.WriteLine();
    Console.WriteLine("跨机：");
    Console.WriteLine("  rtf serve [--bind IP] [--port N]    起服务，等对端来调");
    Console.WriteLine("  rtf call <host:port> pair <短码>    向对端回送短码");
    Console.WriteLine("  rtf put <host:port> <本地文件> <远端路径>  把本地文件写到远端（内容逐字读、程序转义）");
    Console.WriteLine("  rtf batch <host:port> --file <calls.xml>  一次发 N 条调用，逐条报结果（[--summary] 只报结论）");
    Console.WriteLine("  rtf call <host:port> <工具名> 键 值...  向对端发一条工具调用");
    Console.WriteLine("      可选：--summary 只打一行结论 · --xml 只打原始回执 · --max-chars N 限制输出长度（默认 4000）");
    Console.WriteLine("      退出码：0 成功 · 10 受控模式没开 · 11 未配对 · 12 工具未授权 · 13 参数不合规");
    Console.WriteLine("              14 工具跑了但失败 · 15 越出允许范围 · 17 本机规则拒绝 · 1 其它失败");
    Console.WriteLine("      **不要**在 rtf call 后面接 | head —— 那样退出码会变成 head 的 0，远端失败会显示成功。");
    Console.WriteLine();
    Console.WriteLine("状态文件: " + GateStore.DefaultPath() + "（环境变量 RTF_GATE_FILE 可改）");
    return 0;
}