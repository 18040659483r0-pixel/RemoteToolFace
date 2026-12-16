using System.Xml.Linq;

namespace RemoteToolFace;

/// <summary>
/// 消息分派：收到一条信封 → 过本机两道闸 → 原样交给 runtime → 回执封回去。
///
/// 职责划分（这是改造的核心）：
///   ① 身份闸：只有已配对的那个节点能发请求（本层判）
///   ② 工具授权闸：这个对端能不能用这个工具名（本层判）
///   ③ 执行范围：路径 / 命令允许不允许（runtime 判 —— 执行者才知道自己的边界）
///
/// 为什么不翻译工具名：远端直接发 WB 的真实工具名（read / exec / web_fetch …），
/// 本层只检查「有没有资格」，不做「A 分类对应 B 工具」的映射。
/// 映射层一旦存在，就会漏掉将来新增的工具 —— 而漏掉的方式是静默的。
/// </summary>
public static class Dispatch
{
    public static async Task<Envelope> HandleAsync(
        Envelope req, string storePath, IFaceClient? face = null,
        string? peerEndpoint = null, CancellationToken ct = default)
    {
        var gate = GateStore.Load(storePath);

        // 实例身份闸：本实例设了 WB-AGENT 名字时，每条非探询请求都必须带对的名字与配对码。
        // 同一主机上跑多个 WB 实例时，靠它精确连到「你想找的那一个」，而不是撞上端口上的另一个。
        if (!string.IsNullOrEmpty(gate.AgentName) && req.Kind != Envelope.Kinds.Ping)
        {
            if (!string.Equals(req.Agent, gate.AgentName, StringComparison.Ordinal))
            {
                gate.RecordCall("(identity)", false, "AGENT_MISMATCH", DateTimeOffset.Now);
                SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolDenied,
                    subject: "(identity)", peer: req.From,
                    detail: "实例名不符：本实例 " + gate.AgentName + "，请求找 " + req.Agent, ok: false);
                return Error(req, "AGENT_MISMATCH", "实例名不符：本实例 " + gate.AgentName + "，你找的是 " + req.Agent);
            }
            if (!string.Equals(req.Code, gate.PairCode, StringComparison.Ordinal))
            {
                gate.RecordCall("(identity)", false, "BAD_CODE", DateTimeOffset.Now);
                SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolDenied,
                    subject: "(identity)", peer: req.From, detail: "配对码不符", ok: false);
                return Error(req, "BAD_CODE", "配对码不符");
            }
        }

        // ①-b 签名身份（2026-12-17）：请求带了 KeyId + Signature，就按「长期钥匙」认人。
        // 为什么：机器名 / IP 一变，旧式按名字配对就对不上了；换成钥匙说了算，换网改名都不影响。
        // 无签名的老请求仍走下面的按名字校验（向后兼容，四端重配后可去掉）。
        if (req.Kind != Envelope.Kinds.Pair && req.Kind != Envelope.Kinds.Ping
            && !string.IsNullOrEmpty(req.KeyId) && !string.IsNullOrEmpty(req.Signature))
        {
            var signedPeer = gate.FindPeerByKeyId(req.KeyId);
            if (signedPeer is null)
            {
                gate.RecordCall("(request)", false, "NOT_PAIRED", DateTimeOffset.Now);
                SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolDenied,
                    subject: "(request)", peer: req.KeyId, detail: "未配对钥匙", ok: false);
                return Error(req, "NOT_PAIRED", $"未配对钥匙: {req.KeyId}");
            }
            var vr = EnvelopeSigning.Verify(req, signedPeer.PublicKeyPem);
            if (!vr.IsValid)
            {
                var code = vr.FailureReason switch
                {
                    CryptoAuth.RsaSha256.Models.VerificationFailureReason.TimestampExpired => "STALE",
                    CryptoAuth.RsaSha256.Models.VerificationFailureReason.ReplayDetected => "REPLAY",
                    _ => "BAD_SIGNATURE",
                };
                gate.RecordCall("(request)", false, code, DateTimeOffset.Now);
                SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolDenied,
                    subject: "(request)", peer: signedPeer.Node, detail: code + ": " + vr.Message, ok: false);
                return Error(req, code, $"签名校验失败（{code}）：{vr.Message}");
            }
            // 验签通过 ⇒ 身份就是这把钥匙的主人；下游按配对时记的那个名字走。
            // 注意：改的是拷贝，不是原报文 —— 原报文保持签名时的样子，重放时才能被认出是重放。
            var normalized = req.Clone();
            normalized.From = signedPeer.Node;
            req = normalized;
        }

        Envelope result;
        switch (req.Kind)
        {
            case Envelope.Kinds.Pair:
                result = HandlePair(req, gate, storePath);
                break;

            case Envelope.Kinds.Request:
            {
                // 路由：同一台电脑上多个 WB 实例共用这一份技能 —— 按「目标实例名」找它自己的端点。
                // 没点名就走旧行为（默认端点），单个实例的老用法不变。
                IFaceClient target;
                if (face is not null) target = face;
                else if (!string.IsNullOrEmpty(req.Instance))
                {
                    var inst = InstanceRegistry.Find(storePath, req.Instance);
                    if (inst is null)
                        return Error(req, "UNKNOWN_INSTANCE",
                            $"本机没有接入名为 {req.Instance} 的 WB 实例（先 rtf attach {req.Instance} …）");
                    target = new RemoteFaceClient(inst.SocketPath, inst.TokenPath);
                }
                else target = new RemoteFaceClient();
                result = await HandleRequestAsync(req, gate, target, storePath, ct);
                break;
            }

            case Envelope.Kinds.Ping:
                // 探询：无副作用 —— 不执行工具、不改闸门状态、不重新配对。
                result = HandlePing(req, gate);
                break;

            default:
                return Error(req, "BAD_REQUEST", $"未知 Kind: {req.Kind}");
        }

        // 记录工作状况并落盘：跨 session 续连靠这几个字段（谁、何时、哪个工具、成没成）
        if (!string.IsNullOrEmpty(peerEndpoint))
            gate.RecordSeen(peerEndpoint!, DateTimeOffset.Now);
        GateStore.Save(storePath, gate);
        return result;
    }

    // 事件日志与状态文件同目录：一个地方定了，别处都不用再记路径
    private static string EventPathOf(string storePath)
        => SecureLink.EventStore.DefaultPathFor(storePath);

    /// <summary>
    /// 回一条 Pong。2026-12-06 · OC 交接 P0-2：探询必须是「无副作用」的。
    ///
    /// 为什么未配对也回：控制端要知道「对端开没开机」，这不需要信任关系；
    /// 但只给平台/版本/协议这类不敏感信息 —— 授权清单只在对端已经配对时才给，
    /// 免得任何路过的人都能问出「这台机器开了哪些工具」。
    /// </summary>
    private static Envelope HandlePing(Envelope req, RemoteGate gate)
    {
        var platform = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsMacOS() ? "macos"
            : OperatingSystem.IsLinux() ? "linux" : "unknown";
        var version = typeof(Dispatch).Assembly.GetName().Version?.ToString(3) ?? "?";

        var x = new XElement("Pong",
            new XElement("Platform", platform),
            new XElement("Version", version),
            new XElement("Protocol", "1"),
            new XElement("State", gate.State.ToString()));
        if (!string.IsNullOrEmpty(gate.AgentName)) x.Add(new XElement("Agent", gate.AgentName));

        // 授权清单只给已配对的对端 —— 未配对者无权知道这台机器开了哪些工具。
        if (gate.State is GateState.PairedOpen or GateState.PairedButClosed)
            x.Add(new XElement("Granted", gate.Grants.ToString()));

        return Envelope.New(Envelope.Kinds.Response, req.To, req.From, x.ToString());
    }

    private static Envelope HandlePair(Envelope req, RemoteGate gate, string storePath)
    {
        var keyId = req.KeyId ?? "";
        var pubKey = req.PubKey ?? "";

        // 交来的公钥必须真的对应它报的指纹（KeyId 是公钥的 SHA-256 前 16 位）
        if (!string.IsNullOrEmpty(keyId) || !string.IsNullOrEmpty(pubKey))
        {
            if (string.IsNullOrEmpty(keyId) || string.IsNullOrEmpty(pubKey)
                || !string.Equals(SecureLink.LocalSigningKey.ComputeKeyId(pubKey), keyId, StringComparison.Ordinal))
            {
                gate.RecordCall("pair", false, "BAD_KEY", DateTimeOffset.Now);
                return Error(req, "BAD_KEY", "公钥与指纹不符（KeyId 必须是公钥的 SHA-256 前 16 位）");
            }
            // 配对请求本身也要签名：用交来的公钥验它自己，防半路换公钥
            if (string.IsNullOrEmpty(req.Signature)
                || !EnvelopeSigning.Verify(req, pubKey).IsValid)
            {
                gate.RecordCall("pair", false, "BAD_SIGNATURE", DateTimeOffset.Now);
                return Error(req, "BAD_SIGNATURE", "配对请求签名无效");
            }
        }

        var r = gate.AcceptCode(req.From, req.Payload.Trim(), keyId, pubKey);
        gate.RecordCall("pair", r == PairingResult.Accepted, r.ToString(), DateTimeOffset.Now);
        SecureLink.EventStore.Append(EventPathOf(storePath),
            r == PairingResult.Accepted ? SecureLink.EventKinds.TrustPaired : SecureLink.EventKinds.TrustRejected,
            subject: "pair", peer: req.From, detail: r.ToString(), ok: r == PairingResult.Accepted);
        GateStore.Save(storePath, gate);
        return Envelope.New(Envelope.Kinds.Response, req.To, req.From, r.ToString());
    }

    private static async Task<Envelope> HandleRequestAsync(
        Envelope req, RemoteGate gate, IFaceClient face, string storePath, CancellationToken ct)
    {
        // ① 身份闸
        if (!gate.IsPaired(req.From))
        {
            gate.RecordCall("(request)", false, "NOT_PAIRED", DateTimeOffset.Now);
            SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolDenied,
                subject: "(request)", peer: req.From, detail: "未配对节点", ok: false);
            return Error(req, "NOT_PAIRED", $"未配对节点: {req.From}");
        }

        XElement call;
        try { call = XElement.Parse(req.Payload); }
        catch { return Error(req, "BAD_REQUEST", "Payload 不是合法 XML"); }

        if (call.Name.LocalName != "call")
            return Error(req, "BAD_REQUEST", "Payload 必须是一个 call 元素");

        var tool = (string?)call.Element("name") ?? "";
        if (string.IsNullOrEmpty(tool))
            return Error(req, "BAD_REQUEST", "call 里缺少 name");

        // ② 工具授权闸：直接按真实工具名判
        if (!gate.AllowsTool(req.From, tool))
        {
            gate.RecordCall(tool, false, "TOOL_NOT_GRANTED", DateTimeOffset.Now, req.From);
            SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolDenied,
                subject: tool, peer: req.From, detail: "未对本节点授权", ok: false);
            return Error(req, "TOOL_NOT_GRANTED", $"工具 {tool} 未对本节点授权");
        }

        // ③ 原样转给 runtime：外露与否、范围允不允许，都由它判
        var reply = await face.CallAsync($"RemoteToolFace/{req.From}", call, ct);
        gate.RecordCall(tool, reply.Ok, reply.ErrorCode, DateTimeOffset.Now, req.From);
        SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolCalled,
            subject: tool, peer: req.From,
            detail: reply.Ok ? (reply.Output.Length > 120 ? reply.Output[..120] + "…" : reply.Output) : reply.ErrorMessage,
            ok: reply.Ok);
        return Reply(req, reply);
    }

    private static Envelope Reply(Envelope req, FaceReply reply)
    {
        var x = new XElement("FaceResponse",
            new XElement("Tool", reply.Tool),
            new XElement("Truncated", reply.Truncated));

        // 2026-12-06 · OC 复盘 P0-1：无论成败都带 Output。
        // 以前只在成功时带 Output，失败时远端 AI 只读到「原因见输出」却没有输出 ——
        // 001/002 那 11 次盲失败就是这么来的。
        x.Add(new XElement("Output", reply.Output ?? ""));
        if (!reply.Ok)
            x.Add(new XElement("Error",
                new XAttribute("code", reply.ErrorCode ?? "INTERNAL"),
                reply.ErrorMessage ?? ""));

        return Envelope.New(Envelope.Kinds.Response, req.To, req.From, x.ToString());
    }

    private static Envelope Error(Envelope req, string code, string msg)
        => Reply(req, new FaceReply(false, "", "", code, msg, false));
}
