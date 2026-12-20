using System.Diagnostics;
using System.Xml.Linq;
using RemoteToolFace;
using SecureLink;

args = FaceText.TakeLanguage(args);

var storePath = GateStore.DefaultPath();
var eventPath = SecureLink.EventStore.DefaultPathFor(storePath);
if (args.Length == 0) return Usage();

// Read the version from assembly metadata (the source is <Version> in Cli.csproj; written in that one place only)
if (args[0] is "--version" or "-v" or "version")
{
    var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
    Console.WriteLine("rtf " + (v is null ? FaceText.T("(unknown)") : v.ToString(3)));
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
            // The window is a separate process: a command exits when it finishes, while the window stays up showing status.
            // Look for the window program in the same directory (shipped together in dist); when found, hand it to the system to start.
            var exe = OperatingSystem.IsWindows() ? "rtfui.exe" : "rtfui";
            var path = Path.Combine(AppContext.BaseDirectory, exe);
            if (!File.Exists(path))
            {
                Console.Error.WriteLine(FaceText.T("Window program not found: ") + path);
                Console.Error.WriteLine(FaceText.T("Hint: the release directory should contain ") + exe + FaceText.T("; in a source tree run dotnet publish RemoteToolFace/Ui first."));
                return 1;
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

            // Wait a few seconds for the heartbeat to appear: serve uses it to decide whether the window is running,
            // otherwise a user who runs ui and then serve at once hits the gap before the first heartbeat is written.
            var beatSeen = false;
            for (var i = 0; i < 40; i++)
            {
                if (SecureLink.UiPresence.IsFresh(storePath, 10)) { beatSeen = true; break; }
                System.Threading.Thread.Sleep(100);
            }
            if (beatSeen) Console.WriteLine(FaceText.T("Window started: ") + path);
            else
            {
                Console.WriteLine(FaceText.T("Window started (but no heartbeat within 4 seconds): ") + path);
                Console.WriteLine(FaceText.T("If no window appears on the desktop, the graphical environment may be unavailable or the program reported an error; check stderr in the same directory or run it directly ") + path);
            }
            return 0;
        }

        case "events":
        {
            var count = 20;
            for (var i = 0; i + 1 < rest.Length; i++)
                if (rest[i] == "--count" && int.TryParse(rest[i + 1], out var c) && c > 0) count = c;

            var list = SecureLink.EventStore.Recent(eventPath, count);
            Console.WriteLine(FaceText.T("Event file : ") + eventPath);
            Console.WriteLine(FaceText.T("latest ") + list.Count + FaceText.T(" entries (old → new):"));
            Console.WriteLine();
            foreach (var e in list)
            {
                Console.WriteLine((e.Ok ? "✅ " : "❌ ") + e.At + "  " + e.Kind);
                if (!string.IsNullOrEmpty(e.Subject)) Console.WriteLine(FaceText.T("     subject: ") + e.Subject);
                if (!string.IsNullOrEmpty(e.Peer)) Console.WriteLine(FaceText.T("     peer: ") + e.Peer);
                if (!string.IsNullOrEmpty(e.Detail)) Console.WriteLine(FaceText.T("     detail: ") + e.Detail);
            }
            if (list.Count == 0) Console.WriteLine(FaceText.T("(no events yet)"));
            return 0;
        }

        case "status":
        {
            // 2026-12-06 · OC review P0-4: split into two sections.
            // Before this only the [server] half was printed, so a controller could not see "whom I connected to",
            // and a new session seeing only Unpaired assumed it had never paired -- and had to ask the owner again.
            Console.WriteLine(FaceText.T("State file : ") + storePath);
            Console.WriteLine();
            Console.WriteLine(FaceText.T("──────── [server] who connected to me (gate.xml) ────────"));
            Console.WriteLine(FaceText.T("State     : ") + gate.State);
            Console.WriteLine(FaceText.T("Paired peers : ") + (gate.PairedNodes.Length == 0 ? FaceText.T("(none)") : string.Join(" · ", gate.PairedNodes) + "（" + gate.PairedNodes.Length + FaceText.T(" item(s))")));
            foreach (var (node, calls, lastTool, lastOk, lastErr) in gate.PeerStats())
                Console.WriteLine("  · " + node + FaceText.T(" — ok ") + calls + FaceText.T(" times")
                    + (lastTool is null ? FaceText.T(" · no calls yet") : FaceText.T(" · latest ") + lastTool + (lastOk ? FaceText.T(" succeeded") : FaceText.T(" failed ") + (lastErr ?? ""))));
            Console.WriteLine(FaceText.T("Authorized tools: ") + gate.Grants);
            var ws = gate.WorkStatus();
            Console.WriteLine(FaceText.T("Last peer : ") + (ws.PeerEndpoint ?? FaceText.T("(no transfer yet)")));
            Console.WriteLine(FaceText.T("Last transfer : ") + (ws.LastSeenAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? FaceText.T("(none)")));
            Console.WriteLine(FaceText.T("Last tool : ") + (ws.LastTool ?? FaceText.T("(none)")));
            Console.WriteLine(FaceText.T("Last result : ") + (ws.LastTool is null ? FaceText.T("(none)") : (ws.LastOk ? FaceText.T("succeeded") : (FaceText.T("failed ") + (ws.LastErrorCode ?? "?")))));
            Console.WriteLine(FaceText.T("Success count : ") + ws.CallCount);
            Console.WriteLine();

            Console.WriteLine(FaceText.T("──────── [client] whom I connected to (peers.xml) ────────"));
            var peers = PeersStore.Load(PeersStore.DefaultPath());
            if (peers.Peers.Length == 0)
            {
                Console.WriteLine(FaceText.T("(never connected to any peer)"));
            }
            else
            {
                foreach (var p in peers.Peers)
                {
                    Console.WriteLine(FaceText.T("Peer     : ") + p.Endpoint + (string.IsNullOrEmpty(p.Name) || p.Name == p.Endpoint.Split(':')[0] ? "" : "（" + p.Name + "）"));
                    Console.WriteLine(FaceText.T("  Paired at : ") + (string.IsNullOrEmpty(p.PairedAt) ? FaceText.T("(not recorded)") : p.PairedAt));
                    Console.WriteLine(FaceText.T("  Authorized : ") + (string.IsNullOrEmpty(p.Granted) ? FaceText.T("(not probed yet; ask with rtf peers --probe)") : p.Granted));
                    Console.WriteLine(FaceText.T("  Last transfer: ") + (string.IsNullOrEmpty(p.LastSeen) ? FaceText.T("(none)") : p.LastSeen));
                    Console.WriteLine(FaceText.T("  Last result: ") + (p.LastOk == "true" ? FaceText.T("succeeded") : (string.IsNullOrEmpty(p.LastError) ? FaceText.T("failed") : FaceText.T("failed ") + p.LastError)));
                }
            }
            Console.WriteLine();
            Console.WriteLine(FaceText.T("Note: (1) both sections live in the status file and the peer registry; wb reset does not touch them —"));
            Console.WriteLine(FaceText.T("      the connection should be cut only when the peer revokes or the owner explicitly asks;"));
            Console.WriteLine(FaceText.T("      (2) the registry only records whom I connected to and whether it worked; it holds no token — having it cannot connect you to a peer;"));
            Console.WriteLine(FaceText.T("      (3) the allowed range of paths and commands is decided by the runtime; this layer keeps no allow-list."));
            return 0;
        }

        case "peers":
        {
            // 2026-12-06 · OC review P0-4: query the peer registry.
            // --probe sends side-effect-free probes only and runs no tool (a hard requirement of OC handover P0-2).
            var path = PeersStore.DefaultPath();
            var snap = PeersStore.Load(path);
            Console.WriteLine(FaceText.T("Registry file : ") + path);

            var probe = Array.IndexOf(rest, "--probe") >= 0;
            if (probe)
            {
                Console.WriteLine(FaceText.T("(probe mode: asks only \"are you there, what platform\"; runs no tool and changes no gate)"));
                var changed = false;
                foreach (var p in snap.Peers)
                {
                    Console.Write(FaceText.T("  probe ") + p.Endpoint + " ... ");
                    try
                    {
                        await using var link = await ServerLink.ConnectAsync(p.Endpoint, storePath);
                        await link.SendAsync(new MessageFrame(
                            Envelope.New(Envelope.Kinds.Ping, Environment.MachineName, "server", "").Serialize()));
                        var rep = await link.ReceiveAsync(TimeSpan.FromSeconds(5));
                        if (rep is null) { Console.WriteLine(FaceText.T("no reply")); p.LastOk = "false"; p.LastError = "NO_REPLY"; changed = true; continue; }
                        var x = XElement.Parse(Envelope.Parse(rep.Text).Payload);
                        if (x.Name.LocalName != "Pong") { Console.WriteLine(FaceText.T("reply is not Pong")); continue; }
                        p.LastSeen = DateTimeOffset.Now.ToString("O");
                        p.LastOk = "true";
                        p.LastError = "";
                        // 2026-12-06 · version handshake: record the peer's platform and version in the registry
                        var ag = (string?)x.Element("Agent");
                        if (!string.IsNullOrEmpty(ag)) p.Agent = ag;
                        var plat = (string?)x.Element("Platform");
                        var ver = (string?)x.Element("Version");
                        if (!string.IsNullOrEmpty(plat)) p.Platform = plat;
                        if (!string.IsNullOrEmpty(ver)) p.Version = ver;
                        var granted = (string?)x.Element("Granted");
                        if (!string.IsNullOrEmpty(granted)) p.Granted = granted;
                        changed = true;
                        Console.WriteLine(FaceText.T("online · platform ") + (string?)x.Element("Platform")
                            + FaceText.T(" · version ") + (string?)x.Element("Version")
                            + FaceText.T(" · state ") + (string?)x.Element("State")
                            + (string.IsNullOrEmpty(granted) ? FaceText.T(" · unauthorized list (unpaired)") : FaceText.T(" · authorized ") + granted));
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine(FaceText.T("unreachable (") + ex.Message + "）");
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
                Console.WriteLine(FaceText.T("(never connected to any peer)"));
                return 0;
            }
            foreach (var p in snap.Peers)
            {
                Console.WriteLine();
                Console.WriteLine(FaceText.T("Peer     : ") + p.Endpoint);
                Console.WriteLine(FaceText.T("  Name   : ") + (string.IsNullOrEmpty(p.Name) ? FaceText.T("(none)") : p.Name));
                Console.WriteLine(FaceText.T("  Paired at : ") + (string.IsNullOrEmpty(p.PairedAt) ? FaceText.T("(not recorded)") : p.PairedAt));
                Console.WriteLine(FaceText.T("  Authorized : ") + (string.IsNullOrEmpty(p.Granted) ? FaceText.T("(not probed)") : p.Granted));
                Console.WriteLine(FaceText.T("  Protocol   : ") + (string.IsNullOrEmpty(p.Protocol) ? "1" : p.Protocol));
                Console.WriteLine(FaceText.T("  Last transfer: ") + (string.IsNullOrEmpty(p.LastSeen) ? FaceText.T("(none)") : p.LastSeen));
                Console.WriteLine(FaceText.T("  Last result: ") + (p.LastOk == "true" ? FaceText.T("succeeded") : (string.IsNullOrEmpty(p.LastError) ? FaceText.T("failed") : FaceText.T("failed ") + p.LastError)));
            }
            Console.WriteLine();
            Console.WriteLine(FaceText.T("Hint: the registry only records whom I connected to and whether it worked; it holds no token — having it cannot connect you to a peer."));
            Console.WriteLine(FaceText.T("      to probe whether a peer is still alive, use a ping envelope (no side effects, runs no tool)."));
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
                    Console.Error.WriteLine(FaceText.T("--ttl must be 1 to 60 minutes"));
                    return 2;
                }
                ttl = TimeSpan.FromMinutes(minutes);
            }

            var s = gate.BeginPairing(ttl);
            GateStore.Save(storePath, gate);
            SecureLink.EventStore.Append(eventPath, SecureLink.EventKinds.PairCodeIssued,
                subject: "rtf pair", detail: FaceText.T("code validity ") + ttl.TotalMinutes.ToString("0") + FaceText.T(" minutes"));
            Console.WriteLine(FaceText.T("=== Pairing code ==="));
            Console.WriteLine(FaceText.T("  code: ") + s.Code);
            Console.WriteLine(FaceText.T("  valid until: ") + s.ExpiresAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
                              + FaceText.T("(since generated on this machine ") + ttl.TotalMinutes.ToString("0") + FaceText.T(" minutes)"));
            Console.WriteLine(FaceText.T("  state: waiting for pairing — at this moment every tool-face call is refused"));
            Console.WriteLine(FaceText.T("  submit: rtf accept peer-id code"));
            return 0;
        }

        case "accept":
        {
            if (rest.Length < 2)
            {
                Console.Error.WriteLine(FaceText.T("Usage: rtf accept <peer id> <code>"));
                return 2;
            }
            var r = gate.AcceptCode(rest[0], rest[1]);
            GateStore.Save(storePath, gate);
            Console.WriteLine(FaceText.T("result: ") + r + FaceText.T("  · current state: ") + gate.State);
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
                    Console.Error.WriteLine(FaceText.T("--tools must be followed by a list of tool names, e.g. --tools read,list,exec"));
                    return 2;
                }
                foreach (var t in rest[i + 1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    tools.Add(t);
            }

            if (all) tools.AddRange(WellKnownTools.ExposedByRuntime);
            if (tools.Count == 0)
            {
                Console.Error.WriteLine(FaceText.T("to grant authorization: rtf open --tools read,list,exec   or   rtf open --all"));
                Console.Error.WriteLine(FaceText.T("tools usable from a peer (runtime exposed list):"));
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
                subject: "rtf open", detail: FaceText.T("Authorized tools: ") + grant + (openPeer is null ? "" : FaceText.T(" · peer ") + openPeer));
            Console.WriteLine(openPeer is null ? FaceText.T("opened (all paired peers)") : FaceText.T("opened · peer ") + openPeer);
            Console.WriteLine(FaceText.T("Authorized tools: ") + grant);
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
                subject: "rtf close", detail: FaceText.T("state ") + gate.State);
            Console.WriteLine(FaceText.T("closed · state: ") + gate.State + FaceText.T("(new requests are all refused; in-flight requests finish per protocol and then stop)"));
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
                subject: "rtf revoke", detail: FaceText.T("pairing and authorization revoked"));
            Console.WriteLine(FaceText.T("revoked · state: ") + gate.State + FaceText.T("(pairing memory cleared)"));
            return 0;
        }

        case "read":
        {
            if (rest.Length < 1)
            {
                Console.Error.WriteLine(FaceText.T("Usage: rtf read <path> [offset] [limit]"));
                return 2;
            }
            if (gate.PairedNodes.Length == 0)
            {
                Console.Error.WriteLine(FaceText.T("not paired yet, so it cannot run through the runtime. Pair first with rtf pair and rtf accept."));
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
            // Single-instance lock: refuse to start while a serve is already running -- one program instance per skill;
            // several WBs coexist through rtf attach (register each endpoint in the roster) + call --instance.
            if (!string.IsNullOrEmpty(gate.Serving().At))
            {
                Console.Error.WriteLine(FaceText.T("[rtf serve] a serve is already running (") + gate.Serving().At + FaceText.T(") — one instance per skill."));
                Console.Error.WriteLine(FaceText.T("[rtf serve] multiple WBs can coexist: rtf attach <instance name> [instance config directory], and add --instance <instance name> when calling"));
                return 4;
            }

            string? instanceAgent = null, instanceCode = null;
            for (var i = 0; i + 1 < rest.Length; i++)
            {
                if (rest[i] == "--agent") instanceAgent = rest[i + 1];
                if (rest[i] == "--code") instanceCode = rest[i + 1];
            }

            // ── Step 0 hard gate: no service may start while the window is not running ──
            // Bypassing explicitly with --no-ui leaves a trace; without it nothing shows on the desktop -- the lesson from instance 002.
            var noUi = Array.IndexOf(rest, "--no-ui") >= 0;
            if (!SecureLink.UiPresence.IsFresh(storePath))
            {
                if (!noUi)
                {
                    Console.Error.WriteLine(FaceText.T("[rtf serve] the window is not running — refusing to start the service."));
                    Console.Error.WriteLine(FaceText.T("[rtf serve] start the window first: rtf ui"));
                    Console.Error.WriteLine(FaceText.T("[rtf serve] to really start without a window, add --no-ui (it is recorded in the event log)"));
                    SecureLink.EventStore.Append(eventPath, SecureLink.EventKinds.UiGateBlocked,
                        subject: "rtf serve", detail: FaceText.T("Window not running; refusing to start the service"));
                    return 3;
                }
                Console.WriteLine(FaceText.T("[rtf serve] [warning] running without a window (--no-ui) — this operation is not visible on the desktop; check the event log afterwards."));
                SecureLink.EventStore.Append(eventPath, SecureLink.EventKinds.UiGateBypassed,
                    subject: "rtf serve", detail: FaceText.T("--no-ui explicitly bypassed the window gate"));
            }

            Console.WriteLine(FaceText.T("[serve] state file: ") + storePath);
            Console.WriteLine(FaceText.T("[serve] bound to: ") + bind + FaceText.T("(better to give a LAN IP than any; it keeps exposure smaller)"));
            if (!string.IsNullOrEmpty(instanceAgent))
            {
                instanceCode ??= new PairingSession().Code;
                gate.SetIdentity(instanceAgent!, instanceCode);
                Console.WriteLine(FaceText.T("[serve] instance name: ") + instanceAgent + FaceText.T(" · pairing code: ") + instanceCode);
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
            // 2026-12-06 · OC review P0-5: write a local file to the remote side.
            // Content is read verbatim from the local file and XML escaping is the program's own job -- no more exec + PowerShell heredoc.
            // Reuse the whole send/receipt logic of call below (goto case) instead of writing a second copy.
            if (rest.Length < 3)
            {
                Console.Error.WriteLine(FaceText.T("Usage: rtf put <host:port> <local file> <remote path>"));
                Console.Error.WriteLine(FaceText.T("e.g.  rtf put 192.168.101.6:8787 ./index.html E:\\skills\\demo-site\\index.html"));
                return 2;
            }
            string content;
            try { content = File.ReadAllText(rest[1]); }
            catch (Exception ex)
            {
                Console.Error.WriteLine(FaceText.T("[rtf put] failed to read the local file: ") + rest[1] + " — " + ex.Message);
                return 2;
            }
            rest = new[] { rest[0], "write", "path", rest[2], "content", content };
            goto case "call";
        }

        case "call":
        {
            if (rest.Length < 2)
            {
                Console.Error.WriteLine(FaceText.T("Usage: rtf call <host:port> pair <code>"));
                Console.Error.WriteLine(FaceText.T("      rtf call <host:port> <tool name> [argument name argument value]..."));
                Console.Error.WriteLine(FaceText.T("e.g.  rtf call 192.168.2.110:8787 read path /etc/hosts"));
                Console.Error.WriteLine("      rtf call 192.168.2.110:8787 exec command \"uname -s\"");
                Console.Error.WriteLine("      rtf call 192.168.2.110:8787 web_fetch url https://example.com");
                return 2;
            }

            var endpoint = rest[0];
            var from = Environment.MachineName;
            var callSw = System.Diagnostics.Stopwatch.StartNew();
            string? wantAgent = null, wantCode = null, wantInstance = null, asName = null;

            // 2026-12-06 · OC review P0-2: the CLI truncates output itself, so callers no longer need | head / ; echo to judge success.
            // 2026-12-06 · OC review P0-3: --request / --command-file let commands with $ | " < > and CJK paths
            // stop passing through two layers of shell quoting -- read verbatim from a file, zero escaping.
            var summary = false;
            var xmlOnly = false;
            var maxChars = 4000;
            string? requestFile = null;
            string? commandFile = null;
            // 2026-12-06 · OC review 8.2: --shell picks which shell interprets the command on the remote side.
            // auto = chosen from the platform recorded in the registry (Windows → powershell, others → sh).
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
            // --as: self-reported name. Two controllers on one machine share the same machine name (A and B in the same room),
            // and the controlled side would treat them as one peer -- pairing and authorization could not tell them apart.
            if (asName is not null) from = asName;
            var action = rest.Length >= 2 ? rest[1].ToLowerInvariant() : "";

            ILink link;
            try { link = await ServerLink.ConnectAsync(endpoint, storePath); }
            catch (Exception ex)
            {
                Console.Error.WriteLine(FaceText.T("cannot connect ") + endpoint + ": " + ex.Message);
                // 2026-12-06 · P0-4: record even when the connection fails -- "why did it fail last time" is exactly what this table answers.
                // Recording only after a successful connection would miss the most common failure (peer not running, IP changed).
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
                if (rest.Length < 3) { Console.Error.WriteLine(FaceText.T("Usage: rtf call <host:port> pair <code>")); return 2; }
                outgoing = Envelope.New(Envelope.Kinds.Pair, from, "server", rest[2]);
            }
            else
            {
                XElement call;
                if (requestFile is not null)
                {
                    // --request: the whole <call> is read verbatim from a file. Commands with $ | " < > and CJK paths
                    // are fixed the moment the file is written, so neither the local nor the remote shell eats them.
                    try { call = XElement.Parse(File.ReadAllText(requestFile)); }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine(FaceText.T("[rtf call] failed to read the request file: ") + requestFile + " — " + ex.Message);
                        return 2;
                    }
                    if (call.Name.LocalName != "call")
                    {
                        Console.Error.WriteLine(FaceText.T("[rtf call] the root element of the request file must be <call>, but it is <") + call.Name.LocalName + ">");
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

                // --command-file: the command body is read verbatim from a file, replacing / filling <command>
                if (commandFile is not null)
                {
                    try { call.SetElementValue("command", File.ReadAllText(commandFile)); }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine(FaceText.T("[rtf call] failed to read the command file: ") + commandFile + " — " + ex.Message);
                        return 2;
                    }
                }

                // 2026-12-06 · OC review 8.2: the exec command is wrapped according to --shell.
                // Windows goes through PowerShell -EncodedCommand: the command text is sent as base64,
                // no quote, pipe or $ is eaten by the remote shell -- the answer to the 44 cmd /c rounds on instance 002.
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
                            Console.Error.WriteLine(FaceText.T("[rtf call] peer platform unknown; sending the command as-is."));
                            Console.Error.WriteLine(FaceText.T("[rtf call] run rtf peers --probe once to record the platform, or add --shell powershell|cmd|sh explicitly."));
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
                        Console.Error.WriteLine(FaceText.T("[rtf call] --shell accepts only auto|powershell|cmd|sh|raw, got: ") + shellMode);
                        return 2;
                    }
                }

                outgoing = Envelope.New(Envelope.Kinds.Request, from, "server", call.ToString());
            }

            if (wantAgent is not null) { outgoing.Agent = wantAgent; outgoing.Code = wantCode ?? ""; }
            if (wantInstance is not null) outgoing.Instance = wantInstance;

            // Long-term key: every request is signed (identity = public key fingerprint; machine name / IP no longer identify anyone).
            // The public key is handed over at pairing so the peer can verify signatures later.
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
            if (reply is null) { Console.Error.WriteLine(FaceText.T("no reply within 60 seconds")); return 1; }

            var env = Envelope.Parse(reply.Text);

            // 2026-12-06 · OC review P0-2: exit codes follow the error class; a remote failure is non-zero, never guessed from text.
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

            // 2026-12-06 · OC review P0-4: every call writes one entry to the peer registry.
            // A new session sees at a glance with rtf peers "whom I connected to, what the peer granted, whether it worked",
            // and no longer resumes from an address hand-written in memory.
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
                // The registry is a convenience only; failing to write it never blocks the call itself --
                // and having it cannot connect to a peer (no token); losing it only means asking again next time.
            }

            // 2026-12-06 · OC review P2: each call writes one log line (who / which tool / how long / whether it worked)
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
                Console.Error.WriteLine(FaceText.T("[rtf call] output truncated to ") + maxChars + FaceText.T(" chars (were ") + env.Payload.Length + FaceText.T("); to see it all add --max-chars N."));
                Console.Error.WriteLine(FaceText.T("[rtf call] do not judge success by | head — the exit code would become the head command's 0."));
            }
            Console.WriteLine(shown);
            return rc;
        }

        case "batch":
        {
            // 2026-12-06 · OC review P1-8.1: one local exec sends N calls.
            // Motivation: 64 calls on instance 002 meant 64 local execs, burning half the turns for nothing.
            // Semantics unchanged: the runtime still runs them one by one (receive one, run one); a failure does not affect later entries.
            // Usage: rtf batch <host:port> --file <calls.xml> [--summary]
            if (rest.Length < 3)
            {
                Console.Error.WriteLine(FaceText.T("Usage: rtf batch <host:port> --file <calls.xml> [--summary]"));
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
            if (callsFile is null) { Console.Error.WriteLine(FaceText.T("Usage: rtf batch <host:port> --file <calls.xml> [--summary]")); return 2; }

            XElement batchRoot;
            try { batchRoot = XElement.Parse(File.ReadAllText(callsFile)); }
            catch (Exception ex) { Console.Error.WriteLine(FaceText.T("[rtf batch] failed to read the calls file: ") + ex.Message); return 2; }
            var calls = batchRoot.Name.LocalName == "call" ? new[] { batchRoot } : batchRoot.Elements("call").ToArray();
            if (calls.Length == 0) { Console.Error.WriteLine(FaceText.T("[rtf batch] the file has no <call> element")); return 2; }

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
                        + " → " + ((string?)item.Attribute("ok") == "true" ? FaceText.T("succeeded") : FaceText.T("failed ") + ((string?)item.Attribute("code") ?? "")));
            }
            if (!batchSummary) Console.WriteLine(results.ToString());
            Console.WriteLine(FaceText.T("total ") + calls.Length + FaceText.T(" entries,") + (anyFail ? FaceText.T("some failed") : FaceText.T("all succeeded")) + "。");
            return anyFail ? 1 : 0;
        }

        case "calls":
        {
            // 2026-12-06 · OC review P2: recent call log
            var n = 10;
            for (var i = 0; i < rest.Length; i++)
                if (rest[i] == "--count" && i + 1 < rest.Length && int.TryParse(rest[i + 1], out var c) && c > 0) n = c;
            var logPath = CallLog.DefaultPath();
            Console.WriteLine(FaceText.T("Log file : ") + logPath);
            var recent = CallLog.Recent(logPath, n);
            if (recent.Count == 0) { Console.WriteLine(FaceText.T("(no calls recorded yet)")); return 0; }
            Console.WriteLine(FaceText.T("latest ") + recent.Count + FaceText.T(" entries (old → new):"));
            foreach (var cr in recent)
                Console.WriteLine("  " + cr.At + "  " + cr.Peer + "  " + cr.Tool + "  " + cr.ElapsedMs + "ms  " + (cr.Ok == "true" ? FaceText.T("succeeded") : FaceText.T("failed ") + cr.Code));
            return 0;
        }

        case "tools":
        {
            Console.WriteLine(FaceText.T("All WB tools:"));
            foreach (var t in WellKnownTools.All) Console.WriteLine("  " + t);
            Console.WriteLine();
            Console.WriteLine(FaceText.T("exposed by the runtime (callable from a peer):"));
            foreach (var t in WellKnownTools.ExposedByRuntime) Console.WriteLine("  " + t);
            Console.WriteLine();
            Console.WriteLine(FaceText.T("not exposed (a remote call is refused with TOOL_NOT_EXPOSED):"));
            foreach (var t in WellKnownTools.All.Except(WellKnownTools.ExposedByRuntime)) Console.WriteLine("  " + t);
            return 0;
        }

        case "attach":
        {
            // Attach a local WB instance to this skill: name → its own runtime endpoint.
            // Given only a name, it looks for "the endpoint carrying that name" (face-<name>.sock / <name>/face.sock / <name>.sock)
            // -- several instances on one machine each have their own endpoint file, so they never collide.
            if (rest.Length < 1)
            {
                Console.Error.WriteLine(FaceText.T("Usage: rtf attach <instance name> [face.sock path] [--token face.token path]"));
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

            // The second argument may be the endpoint file itself, or an "instance config directory / state directory / remote-tool directory".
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
                    Console.Error.WriteLine(FaceText.T("did not find anything named ") + iname + FaceText.T(" local endpoint (looked in:") + string.Join(" · ", tried) + "）。");
                    Console.Error.WriteLine(FaceText.T("new WB (from 1.3.3.00): the endpoint is created only when controlled mode is entered, and removed on exit:"));
                    Console.Error.WriteLine("  remote_control_mode{state:on,instance:" + iname + "}");
                    Console.Error.WriteLine(FaceText.T("it lives at <instance config directory>/state/remote-tool/face-") + LocalEndpointLocator.SafeName(iname) + ".sock。");
                    Console.Error.WriteLine(FaceText.T("when the endpoint is not in the current directory, pass that instance's config directory (where config.xml lives) as the second argument:"));
                    Console.Error.WriteLine("  rtf attach " + iname + FaceText.T(" <instance config directory>"));
                    return 2;
                }
                Console.WriteLine(FaceText.T("endpoint found automatically: ") + sock);
            }
            else if (!File.Exists(sock))
            {
                Console.Error.WriteLine(FaceText.T("endpoint does not exist: ") + sock + FaceText.T("(first put this WB into controlled mode: remote_control_mode{state:on,instance:") + iname + "}）");
                return 2;
            }
            var inst = InstanceRegistry.Attach(storePath, iname, sock, tok, Environment.MachineName);
            Console.WriteLine(FaceText.T("attached instances ") + inst.Name + " → " + inst.SocketPath);
            return 0;
        }

        case "detach":
        {
            if (rest.Length < 1) { Console.Error.WriteLine(FaceText.T("Usage: rtf detach <instance name>")); return 2; }
            var ok = InstanceRegistry.Detach(storePath, rest[0]);
            Console.WriteLine(ok ? FaceText.T("instance removed ") + rest[0] : FaceText.T("no such instance in the roster ") + rest[0]);
            return ok ? 0 : 1;
        }

        case "instances":
        {
            var snap = InstanceRegistry.Load(storePath);
            Console.WriteLine(FaceText.T("instance roster: ") + InstanceRegistry.PathForState(storePath));
            if (snap.Instances.Length == 0)
            {
                Console.WriteLine(FaceText.T("(no WB instance attached yet; use rtf attach <instance name> [instance config directory])"));
                return 0;
            }
            foreach (var it in snap.Instances)
                Console.WriteLine("  · " + it.Name + " → " + it.SocketPath + (File.Exists(it.SocketPath) ? "" : FaceText.T("(the endpoint is gone)")));
            return 0;
        }

        case "help":
        default:
            return Usage();
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine(FaceText.T("failed: ") + ex.Message);
    return 1;
}

static int Usage()
{
    Console.WriteLine(FaceText.T("rtf — remote tool-face takeover manager"));
    Console.WriteLine();
    Console.WriteLine(FaceText.T("managed here:"));
    Console.WriteLine(FaceText.T("  rtf ui                              open the standalone window (shows status and recent actions)"));
    Console.WriteLine();
    Console.WriteLine(FaceText.T("  rtf status                          show status ([server] who connected to me / [client] whom I connected to)"));
    Console.WriteLine(FaceText.T("  rtf peers                           list the peers I connected to and the latest result (peers.xml)"));
    Console.WriteLine(FaceText.T("  rtf pair [--ttl minutes]             generate a pairing code (default 15 minutes)"));
    Console.WriteLine(FaceText.T("  rtf accept <peer> <code>            send back the code the peer gave"));
    Console.WriteLine(FaceText.T("  rtf open --tools read,list,exec     open and authorize these tools (or --all)"));
    Console.WriteLine(FaceText.T("  rtf close                           close (all new requests refused)"));
    Console.WriteLine(FaceText.T("  rtf revoke                          revoke the pairing"));
    Console.WriteLine(FaceText.T("  rtf tools                           list all WB tools and the exposed list"));
    Console.WriteLine(FaceText.T("  rtf read <path> [offset] [limit]       read once locally through the runtime"));
    Console.WriteLine(FaceText.T("  rtf attach <instance name> [config directory or endpoint path]  attach a local WB instance to the roster"));
    Console.WriteLine(FaceText.T("     new WB endpoint = <instance config directory>/state/remote-tool/face-<instance name>.sock"));
    Console.WriteLine(FaceText.T("     created only when remote_control_mode{state:on,instance:<instance name>} enters controlled mode; removed on leaving it"));
    Console.WriteLine(FaceText.T("  rtf instances                       show the attached instance roster"));
    Console.WriteLine();
    Console.WriteLine(FaceText.T("cross-machine:"));
    Console.WriteLine(FaceText.T("  rtf serve [--bind IP] [--port N]    start the service and wait for peers to call"));
    Console.WriteLine(FaceText.T("  rtf call <host:port> pair <code>    send the code back to the peer"));
    Console.WriteLine(FaceText.T("  rtf put <host:port> <local file> <remote path>  write a local file to the remote side (content read verbatim, escaped by the program)"));
    Console.WriteLine(FaceText.T("  rtf batch <host:port> --file <calls.xml>  send N calls at once and report each result ([--summary] conclusion only)"));
    Console.WriteLine(FaceText.T("  rtf call <host:port> <tool name> key value...  send one tool call to the peer"));
    Console.WriteLine(FaceText.T("      optional: --summary prints a one-line conclusion · --xml prints the raw receipt · --max-chars N limits output length (default 4000)"));
    Console.WriteLine(FaceText.T("      exit codes: 0 ok · 10 controlled mode off · 11 unpaired · 12 tool not authorized · 13 invalid arguments"));
    Console.WriteLine(FaceText.T("              14 the tool ran but failed · 15 outside the allowed range · 17 refused by a local rule · 1 other failure"));
    Console.WriteLine(FaceText.T("      **Do not** pipe rtf call into | head — the exit code would become the head command's 0 and a remote failure would show as success."));
    Console.WriteLine();
    Console.WriteLine(FaceText.T("State file: ") + GateStore.DefaultPath() + FaceText.T("(changeable with the environment variable RTF_GATE_FILE)"));
    return 0;
}