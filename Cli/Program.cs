using System.Xml.Linq;
using RemoteToolFace;
using SecureLink;

var storePath = GateStore.DefaultPath();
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
        case "status":
        {
            Console.WriteLine("状态文件 : " + storePath);
            Console.WriteLine("状态     : " + gate.State);
            Console.WriteLine("已配对端 : " + (gate.PairedNode ?? "(无)"));
            Console.WriteLine("已授权工具: " + gate.Grants);
            Console.WriteLine();
            Console.WriteLine("说明: 路径与命令的允许范围由 runtime 判定，本层不再维护白名单。");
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

            var grant = new ToolGrant(tools);
            gate.Open(grant);
            GateStore.Save(storePath, gate);
            Console.WriteLine("已打开");
            Console.WriteLine("已授权工具: " + grant);
            return 0;
        }

        case "close":
        {
            gate.Close();
            GateStore.Save(storePath, gate);
            Console.WriteLine("已关闭 · 状态: " + gate.State + "（新请求一律拒绝；在途请求按协议跑完再停）");
            return 0;
        }

        case "revoke":
        {
            gate.Revoke();
            GateStore.Save(storePath, gate);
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
            if (gate.PairedNode is null)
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
            var outEnv = await Dispatch.HandleAsync(readEnv, storePath, null, CancellationToken.None);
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

            Console.WriteLine("[serve] 状态文件: " + storePath);
            Console.WriteLine("[serve] 绑定: " + bind + "（建议填局域网 IP 而不是 any，暴露面更小）");
            var loop = new ServerLoop(storePath);
            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
            await loop.RunAsync(bind, port, cts.Token);
            return 0;
        }

        case "call":
        {
            if (rest.Length < 2)
            {
                Console.Error.WriteLine("用法: rtf call <host:port> pair <短码>");
                Console.Error.WriteLine("      rtf call <host:port> <工具名> [参数名 参数值]...");
                Console.Error.WriteLine("例:   rtf call <对端IP>:8787 read path /etc/hosts");
                Console.Error.WriteLine("      rtf call <对端IP>:8787 exec command \"uname -s\"");
                Console.Error.WriteLine("      rtf call <对端IP>:8787 web_fetch url https://example.com");
                return 2;
            }

            var endpoint = rest[0];
            var action = rest[1].ToLowerInvariant();
            var from = Environment.MachineName;

            await using var link = new PlaintextLink();
            try { await link.ConnectAsync(endpoint); }
            catch (Exception ex) { Console.Error.WriteLine("连不上 " + endpoint + ": " + ex.Message); return 1; }

            Envelope outgoing;
            if (action == "pair")
            {
                if (rest.Length < 3) { Console.Error.WriteLine("用法: rtf call <host:port> pair <短码>"); return 2; }
                outgoing = Envelope.New(Envelope.Kinds.Pair, from, "server", rest[2]);
            }
            else
            {
                var call = new XElement("call", new XElement("name", action));
                for (var i = 2; i + 1 < rest.Length; i += 2)
                {
                    var key = rest[i];
                    if (key.StartsWith("--", StringComparison.Ordinal)) key = key.Substring(2);
                    call.Add(new XElement(key, rest[i + 1]));
                }
                outgoing = Envelope.New(Envelope.Kinds.Request, from, "server", call.ToString());
            }

            await link.SendAsync(new MessageFrame(outgoing.Serialize()));
            var reply = await link.ReceiveAsync(TimeSpan.FromSeconds(60));
            if (reply is null) { Console.Error.WriteLine("60 秒内没有回包"); return 1; }

            var env = Envelope.Parse(reply.Text);
            Console.WriteLine(env.Payload);
            return env.Payload.Contains("Error") ? 1 : 0;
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
    Console.WriteLine("  rtf status                          看状态与已授权工具");
    Console.WriteLine("  rtf status                          看当前状态与已授权工具");
    Console.WriteLine("  rtf pair [--ttl 分钟]               生成配对短码（默认 15 分钟）");
    Console.WriteLine("  rtf accept <对端> <短码>            回送对方给的短码");
    Console.WriteLine("  rtf open --tools read,list,exec     打开并授权这些工具（或 --all）");
    Console.WriteLine("  rtf close                           关闭（新请求一律拒绝）");
    Console.WriteLine("  rtf revoke                          撤销配对");
    Console.WriteLine("  rtf tools                           列出 WB 全部工具与外露清单");
    Console.WriteLine("  rtf read <路径> [偏移] [上限]       本机经 runtime 试读一次");
    Console.WriteLine();
    Console.WriteLine("跨机：");
    Console.WriteLine("  rtf serve [--bind IP] [--port N]    起服务，等对端来调");
    Console.WriteLine("  rtf call <host:port> pair <短码>    向对端回送短码");
    Console.WriteLine("  rtf call <host:port> <工具名> 键 值...  向对端发一条工具调用");
    Console.WriteLine();
    Console.WriteLine("状态文件: " + GateStore.DefaultPath() + "（环境变量 RTF_GATE_FILE 可改）");
    return 0;
}