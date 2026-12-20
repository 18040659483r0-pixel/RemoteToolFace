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

Console.WriteLine(FaceText.T("=== 1. Pairing and the state machine ==="));

var gate = new RemoteGate();
Check(FaceText.T("the initial state is unpaired"), gate.State == GateState.Unpaired);

var session = gate.BeginPairing();
Check(FaceText.T("after starting pairing it enters waiting-for-pairing"), gate.State == GateState.AwaitingPairing);
var wrong = session.Code == "000000" ? "111111" : "000000";
Check(FaceText.T("a wrong code is rejected"), gate.AcceptCode("A-node", wrong) == PairingResult.Rejected);
Check(FaceText.T("the correct code passes"), gate.AcceptCode("A-node", session.Code) == PairingResult.Accepted);
Check(FaceText.T("after pairing it is paired but closed"), gate.State == GateState.PairedButClosed && gate.PairedNode == "A-node");
gate.Revoke();
Check(FaceText.T("after revoking, it returns to the revoked state and clears the memory"), gate.State == GateState.Revoked && gate.PairedNode == null);

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 2. Authorization follows real tool names, not categories ==="));

var g = new RemoteGate();
var s0 = g.BeginPairing();
g.AcceptCode("A-node", s0.Code);

Check(FaceText.T("with the gate closed no tool is allowed"), !g.AllowsTool("read"));

g.Open(new ToolGrant(["read", "list"]));
Check(FaceText.T("an open gate plus an authorized tool is allowed"), g.AllowsTool("read") && g.AllowsTool("list"));
Check(FaceText.T("unauthorized tools are still refused"), !g.AllowsTool("exec") && !g.AllowsTool("web_fetch"));

var full = new RemoteGate();
var s1 = full.BeginPairing();
full.AcceptCode("A-node", s1.Code);
full.Open(ToolGrant.All);
Check(FaceText.T("with everything authorized, all ten exposed tools are usable"),
    WellKnownTools.ExposedByRuntime.All(t => full.AllowsTool(t)));
Check(FaceText.T("a tool that is not exposed stays outside the exposed list even when authorized"),
    WellKnownTools.ExposedByRuntime.Contains("index") == false);

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 3. When either gate fails, nothing is forwarded ==="));

var store = Path.Combine(Path.GetTempPath(), "rtf-gate-" + Guid.NewGuid().ToString("N") + ".xml");
var g2 = new RemoteGate();
var s2 = g2.BeginPairing();
g2.AcceptCode("A-node", s2.Code);
GateStore.Save(store, g2);

var fake = new FakeFaceClient();

var intruder = Envelope.New(Envelope.Kinds.Request, "Intruder", "server",
    new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
var r1 = await Dispatch.HandleAsync(intruder, store, fake);
Check(FaceText.T("an unpaired node is refused"), r1.Payload.Contains("NOT_PAIRED"));
Check(FaceText.T("an unpaired node is not forwarded"), fake.Sent.Count == 0);

var paired = Envelope.New(Envelope.Kinds.Request, "A-node", "server",
    new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
var r2 = await Dispatch.HandleAsync(paired, store, fake);
Check(FaceText.T("paired but gate closed → rejected"), r2.Payload.Contains("TOOL_NOT_GRANTED"));
Check(FaceText.T("not forwarded while the gate is closed"), fake.Sent.Count == 0);

var g3 = GateStore.Load(store);
g3.Open(new ToolGrant(["read"]));
GateStore.Save(store, g3);

var execTry = Envelope.New(Envelope.Kinds.Request, "A-node", "server",
    new XElement("call", new XElement("name", "exec"), new XElement("command", "uname -s")).ToString());
var r3 = await Dispatch.HandleAsync(execTry, store, fake);
Check(FaceText.T("an unauthorized tool is refused"), r3.Payload.Contains("TOOL_NOT_GRANTED"));
Check(FaceText.T("not forwarded when not authorized"), fake.Sent.Count == 0);

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 4. Once authorized, pass through verbatim (tool names are not translated) ==="));

var okReq = Envelope.New(Envelope.Kinds.Request, "A-node", "server",
    new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
var r4 = await Dispatch.HandleAsync(okReq, store, fake);
Check(FaceText.T("when authorized, it really is forwarded"), fake.Sent.Count == 1);
Check(FaceText.T("the origin tag carries the peer"), fake.Sent[0].Source.Contains("A-node"));
Check(FaceText.T("tool name passed through verbatim: read"), (string?)fake.Sent[0].Call.Element("name") == "read");
Check(FaceText.T("arguments passed through verbatim"), (string?)fake.Sent[0].Call.Element("path") == "/etc/hosts");
Check(FaceText.T("receipt carried back verbatim"), r4.Payload.Contains("fake-output"));

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 5. All five network tools pass through verbatim ==="));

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
    Check(FaceText.T("tool ") + tool + FaceText.T(" passed through verbatim"), (string?)fake2.Sent[^1].Call.Element("name") == tool);
}

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 6. The runtime's failure receipt is carried back verbatim ==="));

var fakeDenied = new FakeFaceClient
{
    // 2026-12-06 · OC review P0-1: real output must come back on failure too.
    // This case is the gate's teeth -- before, failure cases had empty output, so dropped output went unnoticed.
    NextReply = new FaceReply(false, "read", "stdout: permission denied\nstderr: cannot open /etc/shadow\nexit=1",
        "POLICY_DENIED", FaceText.T("the target is inside the protected range"), false),
};
var d1 = await Dispatch.HandleAsync(okReq, store, fakeDenied);
Check(FaceText.T("the error code is carried back verbatim"), d1.Payload.Contains("POLICY_DENIED"));
Check(FaceText.T("the error reason is carried back verbatim"), d1.Payload.Contains(FaceText.T("protected")));
Check(FaceText.T("[P0-1] output is carried back on failure too"), d1.Payload.Contains("permission denied"));
Check(FaceText.T("[P0-1] the failure receipt carries an Output element"), d1.Payload.Contains("<Output>"));

var fakeClosed = new FakeFaceClient
{
    NextReply = new FaceReply(false, "", "", "GATE_CLOSED", FaceText.T("controlled mode is not on"), false),
};
var d2 = await Dispatch.HandleAsync(okReq, store, fakeClosed);
Check(FaceText.T("carried back honestly when controlled mode is off"), d2.Payload.Contains("GATE_CLOSED"));

var fakeNotExposed = new FakeFaceClient
{
    NextReply = new FaceReply(false, "index", "", "TOOL_NOT_EXPOSED", FaceText.T("that tool is not exposed"), false),
};
var d3 = await Dispatch.HandleAsync(okReq, store, fakeNotExposed);
Check(FaceText.T("a tool outside the exposed list is refused and the refusal carried back verbatim"), d3.Payload.Contains("TOOL_NOT_EXPOSED"));

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 7. Envelope and plaintext link ==="));

var env = Envelope.New(Envelope.Kinds.Request, "A-node", "B-node", "x");
var round = Envelope.Parse(env.Serialize());
Check(FaceText.T("envelope round trip matches"), round.Id == env.Id && round.Kind == env.Kind && round.Payload == env.Payload);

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
Check(FaceText.T("after connecting it is connected"), link.State == LinkState.Connected);
await link.SendAsync(new MessageFrame("ping-frame"));
var echoed = await link.ReceiveAsync(TimeSpan.FromSeconds(5));
var arrived = await serverTask;
Check(FaceText.T("the sent content reaches the other end"), arrived == "ping-frame");
Check(FaceText.T("a reply frame arrives with correct content"), echoed?.Text == "ECHO:ping-frame");
await link.CloseAsync();
Check(FaceText.T("after disconnect it is unconnected"), link.State == LinkState.Disconnected);
listener.Stop();

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 8. Endpoint client (reports errors honestly when there is no endpoint) ==="));

var missing = new RemoteFaceClient("/nonexistent-dir/face.sock", "/nonexistent-dir/face.token");
var missingReply = await missing.CallAsync("test", new XElement("call", new XElement("name", "read")));
Check(FaceText.T("returns FACE_UNAVAILABLE when the endpoint does not exist"), missingReply.ErrorCode == "FACE_UNAVAILABLE");
Check(FaceText.T("never disguises a failure as success"), missingReply.Ok == false);

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 9. The state file keeps it alive (the CLI relies on it across processes) ==="));

var g5 = GateStore.Load(store);
Check(FaceText.T("the authorization list survives a write and read back"), g5.Grants.Allows("read"));
g5.Revoke();
GateStore.Save(store, g5);
var g6 = GateStore.Load(store);
Check(FaceText.T("after revoking, reading back is empty"), g6.State == GateState.Revoked && g6.Grants.Tools.Count == 0);

File.Delete(store);

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 11. One to many: one WB paired with several controllers at once ==="));
{
    var gm = new RemoteGate();
    var sm1 = gm.BeginPairing(); gm.AcceptCode("B-node", sm1.Code);
    var sm2 = gm.BeginPairing(); gm.AcceptCode("C-node", sm2.Code);
    Check(FaceText.T("both peers are remembered"), gm.PairedNodes.Length == 2 && gm.IsPaired("B-node") && gm.IsPaired("C-node"));
    gm.Open(new ToolGrant(["read"]), "B-node");
    gm.Open(new ToolGrant(["exec"]), "C-node");
    Check(FaceText.T("B is allowed read, not exec"), gm.AllowsTool("B-node", "read") && !gm.AllowsTool("B-node", "exec"));
    Check(FaceText.T("C is allowed exec, not read"), gm.AllowsTool("C-node", "exec") && !gm.AllowsTool("C-node", "read"));
    gm.Close("B-node");
    Check(FaceText.T("closing B does not affect C"), !gm.AllowsTool("B-node", "read") && gm.AllowsTool("C-node", "exec"));
    gm.Revoke("C-node");
    Check(FaceText.T("after revoking C, B remains"), gm.IsPaired("B-node") && gm.PairedNodes.Length == 1);
    gm.Revoke();
    Check(FaceText.T("after revoking all, the list is empty"), gm.PairedNodes.Length == 0 && gm.State == GateState.Revoked);
}

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 10. Instance identity (WB-AGENT name + pairing code) ==="));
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
    Check(FaceText.T("instance name and pairing code both match → allowed"), !resOk.Payload.Contains("AGENT_MISMATCH") && !resOk.Payload.Contains("BAD_CODE"));

    var reqAgent = Envelope.New(Envelope.Kinds.Request, "A-node", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    reqAgent.Agent = "wb-b"; reqAgent.Code = "123456";
    var fakeA = new FakeFaceClient();
    var resAgent = await Dispatch.HandleAsync(reqAgent, idStore, fakeA);
    Check(FaceText.T("instance-name mismatch rejected (AGENT_MISMATCH)"), resAgent.Payload.Contains("AGENT_MISMATCH"));
    Check(FaceText.T("instance-name mismatch is not forwarded to the runtime"), fakeA.Sent.Count == 0);

    var reqCode = Envelope.New(Envelope.Kinds.Request, "A-node", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    reqCode.Agent = "wb-a"; reqCode.Code = "000000";
    var fakeC = new FakeFaceClient();
    var resCode = await Dispatch.HandleAsync(reqCode, idStore, fakeC);
    Check(FaceText.T("pairing code mismatch rejected (BAD_CODE)"), resCode.Payload.Contains("BAD_CODE"));

    File.Delete(idStore);
}

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 12. Per-peer statistics (who called how often · last tool used) ==="));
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
    Check(FaceText.T("B's statistics record read"), bTool == "read");
    Check(FaceText.T("C's statistics record list"), cTool == "list");
    Check(FaceText.T("success counts are kept apart (B=1 / C=1)"), bCalls == 1 && cCalls == 1);
    File.Delete(stStore);
}

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 13. Two controllers on one machine (A / B) are told apart by self-reported name ==="));
{
    // A and B share one machine (same machine name): each reports its name with --as,
    // and the controlled side accepts only the one that paired -- the other cannot get in even with the code.
    var abStore = Path.Combine(Path.GetTempPath(), "rtf-ab-" + Guid.NewGuid().ToString("N") + ".xml");
    var gab = new RemoteGate();
    var sab = gab.BeginPairing(); gab.AcceptCode("wb-a", sab.Code);
    gab.Open(new ToolGrant(["read"]), "wb-a");
    GateStore.Save(abStore, gab);

    var fakeAb = new FakeFaceClient();
    var reqA = Envelope.New(Envelope.Kinds.Request, "wb-a", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    var resA = await Dispatch.HandleAsync(reqA, abStore, fakeAb);
    Check(FaceText.T("self-reported wb-a: paired and authorized → allowed"), !resA.Payload.Contains("NOT_PAIRED") && fakeAb.Sent.Count == 1);

    var fakeAb2 = new FakeFaceClient();
    var reqB = Envelope.New(Envelope.Kinds.Request, "wb-b", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    var resB = await Dispatch.HandleAsync(reqB, abStore, fakeAb2);
    Check(FaceText.T("an unpaired wb-b on the same machine → NOT_PAIRED"), resB.Payload.Contains("NOT_PAIRED"));
    Check(FaceText.T("an unpaired wb-b is not forwarded to the runtime"), fakeAb2.Sent.Count == 0);
    File.Delete(abStore);
}

Console.WriteLine();
Console.WriteLine(FaceText.T("=== 14. New WB endpoint location: find face-<name>.sock by instance name ==="));
{
    var cfgDir = Path.Combine(Path.GetTempPath(), "rtf-cfg-" + Guid.NewGuid().ToString("N"));
    var rtDir = Path.Combine(cfgDir, "state", "remote-tool");
    Directory.CreateDirectory(rtDir);
    var sock = Path.Combine(rtDir, "face-wb-001.sock");
    File.WriteAllText(sock, "");

    var found = LocalEndpointLocator.FindExistingSocket("wb-001", cfgDir, out var tried);
    Check(FaceText.T("given the instance config directory: finds state/remote-tool/face-<name>.sock"), found == sock);
    Check(FaceText.T("the first candidate is the new-version path"), tried[0] == sock);

    var foundByName = LocalEndpointLocator.FindExistingSocket("wb-001", rtDir, out _);
    Check(FaceText.T("giving the remote-tool directory directly also finds it"), foundByName == sock);

    Check(FaceText.T("instance-name sanitizing: slashes and the like become underscores"), LocalEndpointLocator.SafeName("a/b c") == "a_b_c");
    Check(FaceText.T("instance-name sanitizing: a single dot is replaced too"), LocalEndpointLocator.SafeName(".") == "_");
    Check(FaceText.T("the token path has the same name in the same directory as the endpoint"), LocalEndpointLocator.TokenPathFor(sock) == Path.Combine(rtDir, "face-wb-001.token"));

    Directory.Delete(cfgDir, recursive: true);
}


Console.WriteLine();
Console.WriteLine(FaceText.T("=== 15. Long-term key identity (signed identity: still recognized by key after a name or IP change) ==="));
{
    var sigDir = Path.Combine(Path.GetTempPath(), "rtf-sign-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(sigDir);
    var sigStore = Path.Combine(sigDir, "gate.xml");
    var fake3 = new FakeFaceClient();

    using var keyA = EnvelopeSigning.LoadLocalKey(sigStore);

    // Setup: this instance is "waiting for pairing"
    var sg = new RemoteGate();
    var sess = sg.BeginPairing();
    GateStore.Save(sigStore, sg);

    // Pair: hand over the public key + sign the pairing message, using the "old name"
    var pairEnv = Envelope.New(Envelope.Kinds.Pair, "OldName-Mac", "server", sess.Code);
    pairEnv.KeyId = keyA.KeyId;
    pairEnv.PubKey = keyA.PublicKeyPem;
    EnvelopeSigning.Sign(pairEnv, keyA);
    var pr = await Dispatch.HandleAsync(pairEnv, sigStore, fake3);
    Check(FaceText.T("a pairing request carrying a key is accepted"), pr.Payload.Contains("Accepted"));

    // Open the gate (authorize read)
    var sg2 = GateStore.Load(sigStore);
    sg2.Open(new ToolGrant(["read"]));
    GateStore.Save(sigStore, sg2);

    // A request under a new name (simulating a system rename after a network change) is accepted as long as the key is right
    var renamed = Envelope.New(Envelope.Kinds.Request, "NewName-Mac", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    EnvelopeSigning.Sign(renamed, keyA);
    var rr = await Dispatch.HandleAsync(renamed, sigStore, fake3);
    Check(FaceText.T("renamed but still recognized by key and accepted"), fake3.Sent.Count == 1 && !rr.Payload.Contains("NOT_PAIRED"));

    // Tamper: change the payload after signing → BAD_SIGNATURE
    var tampered = Envelope.New(Envelope.Kinds.Request, "NewName-Mac", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    EnvelopeSigning.Sign(tampered, keyA);
    tampered.Payload = tampered.Payload.Replace("/etc/hosts", "/etc/shadow");
    var tr = await Dispatch.HandleAsync(tampered, sigStore, fake3);
    Check(FaceText.T("modified after signing → rejected (BAD_SIGNATURE)"), tr.Payload.Contains("BAD_SIGNATURE"));

    // Replay: send the same signed message again → REPLAY
    var rp = await Dispatch.HandleAsync(renamed, sigStore, fake3);
    Check(FaceText.T("replaying the same message → rejected (REPLAY)"), rp.Payload.Contains("REPLAY"));

    // Unknown key (never paired) → NOT_PAIRED
    using var keyB = LocalSigningKey.LoadOrCreate(Path.Combine(sigDir, "other.key"));
    var stranger = Envelope.New(Envelope.Kinds.Request, "OldName-Mac", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    EnvelopeSigning.Sign(stranger, keyB);
    var str = await Dispatch.HandleAsync(stranger, sigStore, fake3);
    Check(FaceText.T("unknown key → NOT_PAIRED"), str.Payload.Contains("NOT_PAIRED"));

    // An old unsigned request: matched by name (not on the list → NOT_PAIRED)
    var unsigned = Envelope.New(Envelope.Kinds.Request, "NewName-Mac", "server",
        new XElement("call", new XElement("name", "read"), new XElement("path", "/etc/hosts")).ToString());
    var ur = await Dispatch.HandleAsync(unsigned, sigStore, fake3);
    Check(FaceText.T("unsigned unknown name → NOT_PAIRED"), ur.Payload.Contains("NOT_PAIRED"));

    Directory.Delete(sigDir, recursive: true);
}

Console.WriteLine();
Console.WriteLine("--- PASS " + pass + " · FAIL " + fail + " ---");
return fail == 0 ? 0 : 1;