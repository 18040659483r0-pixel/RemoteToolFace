using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;
using RemoteToolFace;
using SecureLink;

var pass = 0;
var fail = 0;
void Check(string name, bool ok)
{
    if (ok) { pass++; Console.WriteLine("[PASS] " + name); }
    else { fail++; Console.WriteLine("[FAIL] " + name); }
}

Console.WriteLine("=== 一、配对与状态机 ===");

var gate = new RemoteGate();
Check("初始状态是未配对", gate.State == GateState.Unpaired);

var session = gate.BeginPairing();
Check("开始配对后进入等待配对", gate.State == GateState.AwaitingPairing);
var wrong = session.Code == "000000" ? "111111" : "000000";
Check("错误短码被拒", gate.AcceptCode("A-node", wrong) == PairingResult.Rejected);
Check("正确短码通过", gate.AcceptCode("A-node", session.Code) == PairingResult.Accepted);
Check("配对后是已配对但已关闭", gate.State == GateState.PairedButClosed && gate.PairedNode == "A-node");
gate.Revoke();
Check("撤销后回到撤销态并清记忆", gate.State == GateState.Revoked && gate.PairedNode == null);

Console.WriteLine();
Console.WriteLine("=== 二、授权按真实工具名，不按分类 ===");

var g = new RemoteGate();
var s0 = g.BeginPairing();
g.AcceptCode("A-node", s0.Code);

Check("未开闸时任何工具都不许", !g.AllowsTool("read"));

g.Open(new ToolGrant(["read", "list"]));
Check("已开闸且已授权的工具放行", g.AllowsTool("read") && g.AllowsTool("list"));
Check("未授权的工具仍拒绝", !g.AllowsTool("exec") && !g.AllowsTool("web_fetch"));

var full = new RemoteGate();
var s1 = full.BeginPairing();
full.AcceptCode("A-node", s1.Code);
full.Open(ToolGrant.All);
Check("全部授权时外露的十个工具都可用",
    WellKnownTools.ExposedByRuntime.All(t => full.AllowsTool(t)));
Check("不外露的工具即使授权也不属外露清单",
    WellKnownTools.ExposedByRuntime.Contains("index") == false);

Console.WriteLine();
Console.WriteLine("=== 三、两道闸不通过时，绝不转发 ===");

var store = Path.Combine(Path.GetTempPath(), "rtf-gate-" + Guid.NewGuid().ToString("N") + ".xml");
var g2 = new RemoteGate();
var s2 = g2.BeginPairing();
g2.AcceptCode("A-node", s2.Code);
GateStore.Save(store, g2);

var fake = new FakeFaceClient();

var intruder = Envelope.New(Envelope.Kinds.Request, "Intruder", "server",
    new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
var r1 = await Dispatch.HandleAsync(intruder, store, fake);
Check("未配对节点被拒", r1.Payload.Contains("NOT_PAIRED"));
Check("未配对节点未被转发", fake.Sent.Count == 0);

var paired = Envelope.New(Envelope.Kinds.Request, "A-node", "server",
    new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
var r2 = await Dispatch.HandleAsync(paired, store, fake);
Check("已配对但未开闸被拒", r2.Payload.Contains("TOOL_NOT_GRANTED"));
Check("未开闸时未被转发", fake.Sent.Count == 0);

var g3 = GateStore.Load(store);
g3.Open(new ToolGrant(["read"]));
GateStore.Save(store, g3);

var execTry = Envelope.New(Envelope.Kinds.Request, "A-node", "server",
    new XElement("call", new XElement("name", "exec"), new XElement("command", "uname -s")).ToString());
var r3 = await Dispatch.HandleAsync(execTry, store, fake);
Check("未授权的工具被拒", r3.Payload.Contains("TOOL_NOT_GRANTED"));
Check("未授权时未被转发", fake.Sent.Count == 0);

Console.WriteLine();
Console.WriteLine("=== 四、授权通过后，原样透传（不翻译工具名）===");

var okReq = Envelope.New(Envelope.Kinds.Request, "A-node", "server",
    new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
var r4 = await Dispatch.HandleAsync(okReq, store, fake);
Check("已授权则确实转发", fake.Sent.Count == 1);
Check("来源标识带上对端", fake.Sent[0].Source.Contains("A-node"));
Check("工具名原样透传 read", (string?)fake.Sent[0].Call.Element("name") == "read");
Check("参数原样透传", (string?)fake.Sent[0].Call.Element("path") == "/etc/hosts");
Check("回执原样带回", r4.Payload.Contains("fake-output"));

Console.WriteLine();
Console.WriteLine("=== 五、五个网络工具都能原样透传 ===");

var fake2 = new FakeFaceClient();
var g4 = GateStore.Load(store);
g4.Close();
g4.Open(ToolGrant.All);
GateStore.Save(store, g4);

foreach (var tool in new[] { "web_fetch", "web_search", "http_request", "web_download", "web_search_extract" })
{
    var req = Envelope.New(Envelope.Kinds.Request, "A-node", "server",
        new XElement("call", new XElement("name", tool), new XElement("url", "https://example.com")).ToString());
    await Dispatch.HandleAsync(req, store, fake2);
    Check("工具 " + tool + " 原样透传", (string?)fake2.Sent[^1].Call.Element("name") == tool);
}

Console.WriteLine();
Console.WriteLine("=== 六、runtime 的失败回执原样带回 ===");

var fakeDenied = new FakeFaceClient
{
    // 2026-12-06 · OC 复盘 P0-1：失败时也要带真实输出。
    // 这条用例是闸门的牙 —— 以前失败用例的输出全是空串，输出被丢了也测不出来。
    NextReply = new FaceReply(false, "read", "stdout: permission denied\nstderr: cannot open /etc/shadow\nexit=1",
        "POLICY_DENIED", "目标在受保护范围内", false),
};
var d1 = await Dispatch.HandleAsync(okReq, store, fakeDenied);
Check("错误码原样带回", d1.Payload.Contains("POLICY_DENIED"));
Check("错误原因原样带回", d1.Payload.Contains("受保护"));
Check("[P0-1] 失败时输出也带回", d1.Payload.Contains("permission denied"));
Check("[P0-1] 失败回执里 Output 元素在", d1.Payload.Contains("<Output>"));

var fakeClosed = new FakeFaceClient
{
    NextReply = new FaceReply(false, "", "", "GATE_CLOSED", "受控模式未开启", false),
};
var d2 = await Dispatch.HandleAsync(okReq, store, fakeClosed);
Check("未开受控模式时如实带回", d2.Payload.Contains("GATE_CLOSED"));

var fakeNotExposed = new FakeFaceClient
{
    NextReply = new FaceReply(false, "index", "", "TOOL_NOT_EXPOSED", "该工具不外露", false),
};
var d3 = await Dispatch.HandleAsync(okReq, store, fakeNotExposed);
Check("外露清单外的工具原样带回拒绝", d3.Payload.Contains("TOOL_NOT_EXPOSED"));

Console.WriteLine();
Console.WriteLine("=== 七、信封与明文链路 ===");

var env = Envelope.New(Envelope.Kinds.Request, "A-node", "B-node", "x");
var round = Envelope.Parse(env.Serialize());
Check("信封往返一致", round.Id == env.Id && round.Kind == env.Kind && round.Payload == env.Payload);

var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
var port = ((IPEndPoint)listener.LocalEndpoint).Port;

var serverTask = Task.Run(async () =>
{
    using var accepted = await listener.AcceptTcpClientAsync();
    var s = accepted.GetStream();
    var header = new byte[4];
    await s.ReadExactlyAsync(header.AsMemory());
    var len = BitConverter.ToInt32(header, 0);
    var body = new byte[len];
    await s.ReadExactlyAsync(body.AsMemory());
    var text = Encoding.UTF8.GetString(body);
    var reply = Encoding.UTF8.GetBytes("ECHO:" + text);
    await s.WriteAsync(BitConverter.GetBytes(reply.Length));
    await s.WriteAsync(reply);
    await s.FlushAsync();
    return text;
});

await using var link = new PlaintextLink();
await link.ConnectAsync("127.0.0.1:" + port);
Check("连接后是已连接", link.State == LinkState.Connected);
await link.SendAsync(new MessageFrame("ping-frame"));
var echoed = await link.ReceiveAsync(TimeSpan.FromSeconds(5));
var arrived = await serverTask;
Check("发送内容到达另一端", arrived == "ping-frame");
Check("收到回帧且内容正确", echoed?.Text == "ECHO:ping-frame");
await link.CloseAsync();
Check("断开后是未连接", link.State == LinkState.Disconnected);
listener.Stop();

Console.WriteLine();
Console.WriteLine("=== 八、端点客户端（无端点时如实报错）===");

var missing = new RemoteFaceClient("/nonexistent-dir/face.sock", "/nonexistent-dir/face.token");
var missingReply = await missing.CallAsync("test", new XElement("call", new XElement("name", "read")));
Check("端点不存在时回 FACE_UNAVAILABLE", missingReply.ErrorCode == "FACE_UNAVAILABLE");
Check("不会把失败伪装成成功", missingReply.Ok == false);

Console.WriteLine();
Console.WriteLine("=== 九、状态文件续命（CLI 跨进程靠它）===");

var g5 = GateStore.Load(store);
Check("授权清单能落盘再读回", g5.Grants.Allows("read"));
g5.Revoke();
GateStore.Save(store, g5);
var g6 = GateStore.Load(store);
Check("撤销后读回是空的", g6.State == GateState.Revoked && g6.Grants.Tools.Count == 0);

File.Delete(store);

Console.WriteLine();
Console.WriteLine("=== 十一、一对多：一台 WB 同时被多个控制端配对 ===");
{
    var gm = new RemoteGate();
    var sm1 = gm.BeginPairing(); gm.AcceptCode("B-node", sm1.Code);
    var sm2 = gm.BeginPairing(); gm.AcceptCode("C-node", sm2.Code);
    Check("两个对端都记住", gm.PairedNodes.Length == 2 && gm.IsPaired("B-node") && gm.IsPaired("C-node"));
    gm.Open(new ToolGrant(["read"]), "B-node");
    gm.Open(new ToolGrant(["exec"]), "C-node");
    Check("B 授权 read、未授权 exec", gm.AllowsTool("B-node", "read") && !gm.AllowsTool("B-node", "exec"));
    Check("C 授权 exec、未授权 read", gm.AllowsTool("C-node", "exec") && !gm.AllowsTool("C-node", "read"));
    gm.Close("B-node");
    Check("关 B 不影响 C", !gm.AllowsTool("B-node", "read") && gm.AllowsTool("C-node", "exec"));
    gm.Revoke("C-node");
    Check("撤 C 后 B 仍在", gm.IsPaired("B-node") && gm.PairedNodes.Length == 1);
    gm.Revoke();
    Check("全撤后名单为空", gm.PairedNodes.Length == 0 && gm.State == GateState.Revoked);
}

Console.WriteLine();
Console.WriteLine("=== 十、实例身份（WB-AGENT 名称 + 配对码）===");
{
    var idStore = Path.Combine(Path.GetTempPath(), "rtf-id-" + Guid.NewGuid().ToString("N") + ".xml");
    var gid = new RemoteGate();
    var sid = gid.BeginPairing();
    gid.AcceptCode("A-node", sid.Code);
    gid.Open(ToolGrant.All);
    gid.SetIdentity("wb-a", "123456");
    GateStore.Save(idStore, gid);

    var idFake = new FakeFaceClient();
    var reqOk = Envelope.New(Envelope.Kinds.Request, "A-node", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    reqOk.Agent = "wb-a"; reqOk.Code = "123456";
    var resOk = await Dispatch.HandleAsync(reqOk, idStore, idFake);
    Check("实例名与配对码都对 → 放行", !resOk.Payload.Contains("AGENT_MISMATCH") && !resOk.Payload.Contains("BAD_CODE"));

    var reqAgent = Envelope.New(Envelope.Kinds.Request, "A-node", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    reqAgent.Agent = "wb-b"; reqAgent.Code = "123456";
    var fakeA = new FakeFaceClient();
    var resAgent = await Dispatch.HandleAsync(reqAgent, idStore, fakeA);
    Check("实例名不符被拒（AGENT_MISMATCH）", resAgent.Payload.Contains("AGENT_MISMATCH"));
    Check("实例名不符不转发给 runtime", fakeA.Sent.Count == 0);

    var reqCode = Envelope.New(Envelope.Kinds.Request, "A-node", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    reqCode.Agent = "wb-a"; reqCode.Code = "000000";
    var fakeC = new FakeFaceClient();
    var resCode = await Dispatch.HandleAsync(reqCode, idStore, fakeC);
    Check("配对码不符被拒（BAD_CODE）", resCode.Payload.Contains("BAD_CODE"));

    File.Delete(idStore);
}

Console.WriteLine();
Console.WriteLine("=== 十二、按对端统计（谁调了几次 · 最近用什么工具）===");
{
    var stStore = Path.Combine(Path.GetTempPath(), "rtf-stat-" + Guid.NewGuid().ToString("N") + ".xml");
    var gs = new RemoteGate();
    var ss1 = gs.BeginPairing(); gs.AcceptCode("B-node", ss1.Code);
    var ss2 = gs.BeginPairing(); gs.AcceptCode("C-node", ss2.Code);
    gs.Open(ToolGrant.All);
    GateStore.Save(stStore, gs);

    var fakeS = new FakeFaceClient();
    var reqB = Envelope.New(Envelope.Kinds.Request, "B-node", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    await Dispatch.HandleAsync(reqB, stStore, fakeS);
    var reqC = Envelope.New(Envelope.Kinds.Request, "C-node", "server",
        new XElement("call", new XElement("name", "list"), new XElement("path", "/tmp")).ToString());
    await Dispatch.HandleAsync(reqC, stStore, fakeS);

    var stats = GateStore.Load(stStore).PeerStats();
    string? bTool = null, cTool = null; long bCalls = 0, cCalls = 0;
    foreach (var s in stats)
    {
        if (s.Node == "B-node") { bTool = s.LastTool; bCalls = s.Calls; }
        if (s.Node == "C-node") { cTool = s.LastTool; cCalls = s.Calls; }
    }
    Check("B 的统计记的是 read", bTool == "read");
    Check("C 的统计记的是 list", cTool == "list");
    Check("成功次数各记各的（B=1 / C=1）", bCalls == 1 && cCalls == 1);
    File.Delete(stStore);
}

Console.WriteLine();
Console.WriteLine("=== 十三、同机两个控制端（A / B）靠自报姓名区分 ===");
{
    // A 与 B 挤在同一台机器上（机器名相同）：各自用 --as 报名字，
    // 受控端只认配对过的那个 —— 另一个就算知道配对码也进不来。
    var abStore = Path.Combine(Path.GetTempPath(), "rtf-ab-" + Guid.NewGuid().ToString("N") + ".xml");
    var gab = new RemoteGate();
    var sab = gab.BeginPairing(); gab.AcceptCode("wb-a", sab.Code);
    gab.Open(new ToolGrant(["read"]), "wb-a");
    GateStore.Save(abStore, gab);

    var fakeAb = new FakeFaceClient();
    var reqA = Envelope.New(Envelope.Kinds.Request, "wb-a", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    var resA = await Dispatch.HandleAsync(reqA, abStore, fakeAb);
    Check("自报 wb-a：已配对且已授权 → 放行", !resA.Payload.Contains("NOT_PAIRED") && fakeAb.Sent.Count == 1);

    var fakeAb2 = new FakeFaceClient();
    var reqB = Envelope.New(Envelope.Kinds.Request, "wb-b", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    var resB = await Dispatch.HandleAsync(reqB, abStore, fakeAb2);
    Check("同机的 wb-b 未配对 → NOT_PAIRED", resB.Payload.Contains("NOT_PAIRED"));
    Check("未配对的 wb-b 不转发给 runtime", fakeAb2.Sent.Count == 0);
    File.Delete(abStore);
}

Console.WriteLine();
Console.WriteLine("=== 十四、新版 WB 端点位置：按实例名找 face-<名字>.sock ===");
{
    var cfgDir = Path.Combine(Path.GetTempPath(), "rtf-cfg-" + Guid.NewGuid().ToString("N"));
    var rtDir = Path.Combine(cfgDir, "state", "remote-tool");
    Directory.CreateDirectory(rtDir);
    var sock = Path.Combine(rtDir, "face-wb-001.sock");
    File.WriteAllText(sock, "");

    var found = LocalEndpointLocator.FindExistingSocket("wb-001", cfgDir, out var tried);
    Check("给了实例配置目录：能找到 state/remote-tool/face-<名字>.sock", found == sock);
    Check("候选里第一条就是新版路径", tried[0] == sock);

    var foundByName = LocalEndpointLocator.FindExistingSocket("wb-001", rtDir, out _);
    Check("直接给 remote-tool 目录也能找到", foundByName == sock);

    Check("实例名安全化：斜杠等换成下划线", LocalEndpointLocator.SafeName("a/b c") == "a_b_c");
    Check("实例名安全化：单个点也换掉", LocalEndpointLocator.SafeName(".") == "_");
    Check("令牌路径与端点同名同目录", LocalEndpointLocator.TokenPathFor(sock) == Path.Combine(rtDir, "face-wb-001.token"));

    Directory.Delete(cfgDir, recursive: true);
}


Console.WriteLine();
Console.WriteLine("=== 十五、长期钥匙认人（签名身份：换名换 IP 都认钥匙）===");
{
    var sigDir = Path.Combine(Path.GetTempPath(), "rtf-sign-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(sigDir);
    var sigStore = Path.Combine(sigDir, "gate.xml");
    var fake3 = new FakeFaceClient();

    using var keyA = EnvelopeSigning.LoadLocalKey(sigStore);

    // 准备：本实例处于「等待配对」
    var sg = new RemoteGate();
    var sess = sg.BeginPairing();
    GateStore.Save(sigStore, sg);

    // 配对：交公钥 + 对配对报文签名，名字用「旧名字」
    var pairEnv = Envelope.New(Envelope.Kinds.Pair, "OldName-Mac", "server", sess.Code);
    pairEnv.KeyId = keyA.KeyId;
    pairEnv.PubKey = keyA.PublicKeyPem;
    EnvelopeSigning.Sign(pairEnv, keyA);
    var pr = await Dispatch.HandleAsync(pairEnv, sigStore, fake3);
    Check("带钥匙的配对请求被接受", pr.Payload.Contains("Accepted"));

    // 开闸（授权 read）
    var sg2 = GateStore.Load(sigStore);
    sg2.Open(new ToolGrant(["read"]));
    GateStore.Save(sigStore, sg2);

    // 换了个名字（模拟换网后系统改名）的请求，只要钥匙对 → 认
    var renamed = Envelope.New(Envelope.Kinds.Request, "NewName-Mac", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    EnvelopeSigning.Sign(renamed, keyA);
    var rr = await Dispatch.HandleAsync(renamed, sigStore, fake3);
    Check("换了名字仍按钥匙认人并通过", fake3.Sent.Count == 1 && !rr.Payload.Contains("NOT_PAIRED"));

    // 篡改：签完再改载荷 → BAD_SIGNATURE
    var tampered = Envelope.New(Envelope.Kinds.Request, "NewName-Mac", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    EnvelopeSigning.Sign(tampered, keyA);
    tampered.Payload = tampered.Payload.Replace("/etc/hosts", "/etc/shadow");
    var tr = await Dispatch.HandleAsync(tampered, sigStore, fake3);
    Check("签完被改 → 拒（BAD_SIGNATURE）", tr.Payload.Contains("BAD_SIGNATURE"));

    // 重放：同一条已签报文再发一次 → REPLAY
    var rp = await Dispatch.HandleAsync(renamed, sigStore, fake3);
    Check("同一条报文重放 → 拒（REPLAY）", rp.Payload.Contains("REPLAY"));

    // 陌生钥匙（没配过对）→ NOT_PAIRED
    using var keyB = LocalSigningKey.LoadOrCreate(Path.Combine(sigDir, "other.key"));
    var stranger = Envelope.New(Envelope.Kinds.Request, "OldName-Mac", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    EnvelopeSigning.Sign(stranger, keyB);
    var str = await Dispatch.HandleAsync(stranger, sigStore, fake3);
    Check("陌生钥匙 → NOT_PAIRED", str.Payload.Contains("NOT_PAIRED"));

    // 没签名的老式请求：按名字（不在名单里 → NOT_PAIRED）
    var unsigned = Envelope.New(Envelope.Kinds.Request, "NewName-Mac", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    var ur = await Dispatch.HandleAsync(unsigned, sigStore, fake3);
    Check("未签名的陌生名字 → NOT_PAIRED", ur.Payload.Contains("NOT_PAIRED"));

    Directory.Delete(sigDir, recursive: true);
}

Console.WriteLine();
Console.WriteLine("--- PASS " + pass + " · FAIL " + fail + " ---");
return fail == 0 ? 0 : 1;