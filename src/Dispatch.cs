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
        Envelope req, string storePath, IFaceClient? face = null, CancellationToken ct = default)
    {
        var gate = GateStore.Load(storePath);

        switch (req.Kind)
        {
            case Envelope.Kinds.Pair:
                return HandlePair(req, gate, storePath);

            case Envelope.Kinds.Request:
                return await HandleRequestAsync(req, gate, face ?? new RemoteFaceClient(), ct);

            default:
                return Error(req, "BAD_REQUEST", $"未知 Kind: {req.Kind}");
        }
    }

    private static Envelope HandlePair(Envelope req, RemoteGate gate, string storePath)
    {
        var r = gate.AcceptCode(req.From, req.Payload.Trim());
        GateStore.Save(storePath, gate);
        return Envelope.New(Envelope.Kinds.Response, req.To, req.From, r.ToString());
    }

    private static async Task<Envelope> HandleRequestAsync(
        Envelope req, RemoteGate gate, IFaceClient face, CancellationToken ct)
    {
        // ① 身份闸
        if (!string.Equals(req.From, gate.PairedNode, StringComparison.Ordinal))
            return Error(req, "NOT_PAIRED", $"未配对节点: {req.From}");

        XElement call;
        try { call = XElement.Parse(req.Payload); }
        catch { return Error(req, "BAD_REQUEST", "Payload 不是合法 XML"); }

        if (call.Name.LocalName != "call")
            return Error(req, "BAD_REQUEST", "Payload 必须是一个 call 元素");

        var tool = (string?)call.Element("name") ?? "";
        if (string.IsNullOrEmpty(tool))
            return Error(req, "BAD_REQUEST", "call 里缺少 name");

        // ② 工具授权闸：直接按真实工具名判
        if (!gate.AllowsTool(tool))
            return Error(req, "TOOL_NOT_GRANTED", $"工具 {tool} 未对本节点授权");

        // ③ 原样转给 runtime：外露与否、范围允不允许，都由它判
        var reply = await face.CallAsync($"RemoteToolFace/{req.From}", call, ct);
        return Reply(req, reply);
    }

    private static Envelope Reply(Envelope req, FaceReply reply)
    {
        var x = new XElement("FaceResponse",
            new XElement("Tool", reply.Tool),
            new XElement("Truncated", reply.Truncated));

        if (reply.Ok)
            x.Add(new XElement("Output", reply.Output));
        else
            x.Add(new XElement("Error",
                new XAttribute("code", reply.ErrorCode ?? "INTERNAL"),
                reply.ErrorMessage ?? ""));

        return Envelope.New(Envelope.Kinds.Response, req.To, req.From, x.ToString());
    }

    private static Envelope Error(Envelope req, string code, string msg)
        => Reply(req, new FaceReply(false, "", "", code, msg, false));
}
