using System.Xml.Serialization;

namespace RemoteToolFace;

/// <summary>
/// 接管状态的可落盘快照。CLI 每条命令是独立进程，状态靠它续命。
/// 只放可序列化的数据，不放行为 —— 行为仍在 RemoteGate 上。
/// </summary>
[XmlRoot("GateSnapshot")]
public sealed class GateSnapshot
{
    [XmlElement("State")]
    public string State { get; set; } = nameof(GateState.Unpaired);

    [XmlElement("PairedNode")]
    public string? PairedNode { get; set; }

    [XmlElement("Grants")]
    public GrantDto Grants { get; set; } = new();

    /// <summary>待配对短码。空 = 没有正在进行的配对。CLI 跨进程靠它接续。</summary>
    [XmlElement("PendingCode")]
    public string? PendingCode { get; set; }

    /// <summary>短码过期时刻（ISO-8601）。</summary>
    [XmlElement("PendingExpiresAt")]
    public string? PendingExpiresAt { get; set; }

    /// <summary>剩余尝试次数。</summary>
    [XmlElement("PendingAttemptsLeft")]
    public int PendingAttemptsLeft { get; set; }

    // ===== 以下为跨 session 续连用的「工作状况」 =====
    // 只增字段、不改旧字段名：旧状态文件仍能读，缺的元素按默认值处理。
    // 为什么单独一组：闸门状态回答「能不能用」，这一组回答「上次做到哪」——
    // 新 session 只读这几行就知道该不该续连、续到哪里。

    /// <summary>最近一次成功通信的对端端点（host:port）。</summary>
    [XmlElement("PeerEndpoint")]
    public string? PeerEndpoint { get; set; }

    /// <summary>最近一次成功通信时刻（ISO-8601）。</summary>
    [XmlElement("LastSeenAt")]
    public string? LastSeenAt { get; set; }

    /// <summary>最近一次调用的工具名。</summary>
    [XmlElement("LastTool")]
    public string? LastTool { get; set; }

    /// <summary>最近一次调用是否成功。</summary>
    [XmlElement("LastOk")]
    public bool LastOk { get; set; }

    /// <summary>最近一次调用的错误码（成功时为空）。</summary>
    [XmlElement("LastErrorCode")]
    public string? LastErrorCode { get; set; }

    /// <summary>累计成功调用次数。</summary>
    [XmlElement("CallCount")]
    public long CallCount { get; set; }

    // ===== 服务运行信息（serve 在跑时才有值；窗口靠它显示监听地址）=====

    /// <summary>正在监听的地址:端口。空 = 当前没有在 serve。</summary>
    [XmlElement("ServingAt")]
    public string? ServingAt { get; set; }

    /// <summary>监听启动时刻（ISO-8601）。</summary>
    [XmlElement("ServingSince")]
    public string? ServingSince { get; set; }

    [XmlElement("AgentName")]
    public string? AgentName { get; set; }

    [XmlElement("PairCode")]
    public string? PairCode { get; set; }

    // ===== 多对端（一对多）=====
    // 一台 WB 可同时被多个控制端配对使用：每个对端各有自己的授权与开关。
    // 旧状态文件没有这一段 —— 读到时把旧的 PairedNode/Grants 折成一个对端。

    [XmlArray("PairedPeers")]
    [XmlArrayItem("Peer")]
    public PairedPeerDto[] PairedPeers { get; set; } = [];
}

/// <summary>一个已配对的对端（名字 + 授权 + 是否已开闸）。</summary>
public sealed class PairedPeerDto
{
    [XmlAttribute("node")] public string Node { get; set; } = "";
    /// <summary>对端长期钥匙的公钥指纹（旧状态文件没有，读成空串）。</summary>
    [XmlAttribute("keyId")] public string KeyId { get; set; } = "";
    /// <summary>对端公钥 PEM（验签用）。</summary>
    [XmlElement("PublicKeyPem")] public string PublicKeyPem { get; set; } = "";
    [XmlAttribute("open")] public bool Open { get; set; }
    [XmlElement("Grants")] public GrantDto Grants { get; set; } = new();
    [XmlAttribute("calls")] public long CallCount { get; set; }
    [XmlAttribute("lastTool")] public string? LastTool { get; set; }
    [XmlAttribute("lastOk")] public bool LastOk { get; set; }
    [XmlAttribute("lastError")] public string? LastErrorCode { get; set; }
    [XmlAttribute("lastSeen")] public string? LastSeenAt { get; set; }
}

/// <summary>
/// 授权清单的落盘形状：一串真实工具名。
/// 用元素而不是属性，是为了以后能直接往里加字段（来源、授权时刻等）而不破坏旧文件。
/// </summary>
public sealed class GrantDto
{
    [XmlArray("Tools"), XmlArrayItem("Tool")]
    public string[] Tools { get; set; } = [];

    public ToolGrant ToGrant() => new(Tools);

    public static GrantDto From(ToolGrant g) => new() { Tools = g.Tools.ToArray() };
}