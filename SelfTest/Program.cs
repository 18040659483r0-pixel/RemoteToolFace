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
Console.WriteLine("--- PASS " + pass + " · FAIL " + fail + " ---");
return fail == 0 ? 0 : 1;