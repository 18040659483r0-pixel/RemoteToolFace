using System.Xml.Serialization;

namespace RemoteToolFace;

/// <summary>
/// On-disk snapshot of the takeover state. Each CLI command is a separate process, so its state lives on through this file.
/// Serializable data only, no behaviour -- behaviour stays on RemoteGate.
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

    /// <summary>Pending pairing code. Empty = no pairing in progress. The CLI continues across processes through it.</summary>
    [XmlElement("PendingCode")]
    public string? PendingCode { get; set; }

    /// <summary>When the code expires (ISO-8601).</summary>
    [XmlElement("PendingExpiresAt")]
    public string? PendingExpiresAt { get; set; }

    /// <summary>Remaining attempts.</summary>
    [XmlElement("PendingAttemptsLeft")]
    public int PendingAttemptsLeft { get; set; }

    // ===== Below: the "working condition" used to resume across sessions =====
    // Fields are only added, never renamed: old state files still read, and missing elements take defaults.
    // Why a separate group: the gate state answers "can it be used"; this group answers "how far it got last time" --
    // a new session reads these few lines and knows whether and where to resume.

    /// <summary>Endpoint of the peer in the last successful communication (host:port).</summary>
    [XmlElement("PeerEndpoint")]
    public string? PeerEndpoint { get; set; }

    /// <summary>Time of the last successful communication (ISO-8601).</summary>
    [XmlElement("LastSeenAt")]
    public string? LastSeenAt { get; set; }

    /// <summary>Tool name of the latest call.</summary>
    [XmlElement("LastTool")]
    public string? LastTool { get; set; }

    /// <summary>Whether the latest call succeeded.</summary>
    [XmlElement("LastOk")]
    public bool LastOk { get; set; }

    /// <summary>Error code of the latest call (empty on success).</summary>
    [XmlElement("LastErrorCode")]
    public string? LastErrorCode { get; set; }

    /// <summary>Total successful calls.</summary>
    [XmlElement("CallCount")]
    public long CallCount { get; set; }

    // ===== service run info (set while serve is running; the window shows the listen address from it) =====

    /// <summary>Address:port being listened on. Empty = not serving now.</summary>
    [XmlElement("ServingAt")]
    public string? ServingAt { get; set; }

    /// <summary>When listening started (ISO-8601).</summary>
    [XmlElement("ServingSince")]
    public string? ServingSince { get; set; }

    [XmlElement("AgentName")]
    public string? AgentName { get; set; }

    [XmlElement("PairCode")]
    public string? PairCode { get; set; }

    // ===== multiple peers (one to many) =====
    // One WB may be paired with several controllers at once: each peer has its own authorization and switch.
    // Old state files lack this section -- when read, the old PairedNode/Grants fold into one peer.

    [XmlArray("PairedPeers")]
    [XmlArrayItem("Peer")]
    public PairedPeerDto[] PairedPeers { get; set; } = [];
}

/// <summary>One paired peer (name + authorization + whether the gate is open).</summary>
public sealed class PairedPeerDto
{
    [XmlAttribute("node")] public string Node { get; set; } = "";
    /// <summary>The peer's long-term key fingerprint (absent in old state files, read as empty).</summary>
    [XmlAttribute("keyId")] public string KeyId { get; set; } = "";
    /// <summary>The peer's public key PEM (for signature verification).</summary>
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
/// On-disk shape of the authorization list: a list of real tool names.
/// Elements instead of attributes so that later fields (origin, granted-at, etc.) can be added without breaking old files.
/// </summary>
public sealed class GrantDto
{
    [XmlArray("Tools"), XmlArrayItem("Tool")]
    public string[] Tools { get; set; } = [];

    public ToolGrant ToGrant() => new(Tools);

    public static GrantDto From(ToolGrant g) => new() { Tools = g.Tools.ToArray() };
}