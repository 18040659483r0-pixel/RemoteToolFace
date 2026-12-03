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
