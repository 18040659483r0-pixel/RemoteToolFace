namespace RemoteToolFace;

/// <summary>
/// Takeover state. Unpaired by default -- every request is refused.
/// Only a hands-on action on this machine (side B) moves PairedButClosed to PairedOpen.
/// </summary>
public enum GateState
{
    Unpaired,
    AwaitingPairing,
    PairedButClosed,
    PairedOpen,
    Revoked,
}

/// <summary>
/// Tool authorization: this table answers "which tools this peer may use".
///
/// Use WB's real tool names (read / write / exec / web_fetch …), never invented category names.
/// Why not "five booleans": WB's tools change, and every addition would change the structure;
/// more importantly, invented categories (e.g. merging five network tools into one Network)
/// would make a peer believe there really is a tool called network -- costly to explain and easy to mislead with.
/// </summary>
public sealed class ToolGrant
{
    private readonly HashSet<string> _tools;

    public ToolGrant() { _tools = new HashSet<string>(StringComparer.Ordinal); }

    public ToolGrant(IEnumerable<string> tools)
    {
        _tools = new HashSet<string>(tools ?? [], StringComparer.Ordinal);
    }

    public IReadOnlyCollection<string> Tools => _tools.ToArray();

    public bool Allows(string tool) => !string.IsNullOrEmpty(tool) && _tools.Contains(tool);

    public static ToolGrant None => new();
    public static ToolGrant All => new(WellKnownTools.All);
    public static ToolGrant ReadOnly => new(["read"]);
    public static ToolGrant ReadWrite => new(["read", "list", "write", "edit"]);

    public override string ToString()
        => _tools.Count == 0 ? FaceText.T("(none)") : string.Join(" · ", _tools.OrderBy(x => x, StringComparer.Ordinal));
}

/// <summary>
/// Tool names registered with WB (one-to-one with the runtime's ToolNames).
/// Here they serve only as "a name reference" and "command-line hints"; the runtime still decides:
/// it refuses unregistered names (UNKNOWN_TOOL) and names outside the exposed list (TOOL_NOT_EXPOSED).
/// </summary>
public static class WellKnownTools
{
    public static readonly string[] All =
    [
        "read", "list", "write", "edit", "exec",
        "index", "scope",
        "web_fetch", "web_search", "http_request", "web_download", "web_search_extract",
        "remote_control_mode",
    ];

    /// <summary>The ten the runtime really exposes (kept in line with its ExposedTools).</summary>
    public static readonly string[] ExposedByRuntime =
    [
        "read", "list", "write", "edit", "exec",
        "web_fetch", "web_search", "http_request", "web_download", "web_search_extract",
    ];
}

/// <summary>
/// The manager combining the three gates:
/// (1) pairing (who) -- BeginPairing / AcceptCode
/// (2) tool authorization (which tools) -- Open(grants)
/// (3) execution scope (which directories / commands are reachable) -- judged by the runtime, not here
/// </summary>
/// <summary>One paired peer: its own authorization, its own switch (one to many).</summary>
public sealed class GatePeer
{
    public string Node { get; init; } = "";
    public ToolGrant Grants { get; set; } = ToolGrant.None;
    public bool Open { get; set; }

    /// <summary>The peer's long-term key fingerprint (handed over at pairing; empty = old name-based pairing).</summary>
    public string KeyId { get; set; } = "";

    /// <summary>The peer's public key PEM -- for verifying signatures, public information.</summary>
    public string PublicKeyPem { get; set; } = "";

    // Per-peer call statistics (who called how often · last tool used · whether it worked)
    public long CallCount { get; set; }
    public string? LastTool { get; set; }
    public bool LastOk { get; set; }
    public string? LastErrorCode { get; set; }
    public string? LastSeenAt { get; set; }
}

public sealed class RemoteGate
{
    private readonly object _lock = new();
    private GateState _state = GateState.Unpaired;
    private readonly Dictionary<string, GatePeer> _peers = new(StringComparer.Ordinal);
    private PairingSession? _pending;

    // The working condition used to resume across sessions (in memory only; written with the state on Snapshot)
    private string? _peerEndpoint;
    private DateTimeOffset? _lastSeenAt;
    private string? _lastTool;
    private bool _lastOk;
    private string? _lastErrorCode;
    private long _callCount;
    private string? _servingAt;
    private DateTimeOffset? _servingSince;
    private string? _agentName;
    private string? _pairCode;

    public GateState State
    {
        get
        {
            lock (_lock)
            {
                if (_state == GateState.AwaitingPairing) return GateState.AwaitingPairing;
                if (_peers.Count == 0) return _state == GateState.Revoked ? GateState.Revoked : GateState.Unpaired;
                return _peers.Values.Any(p => p.Open) ? GateState.PairedOpen : GateState.PairedButClosed;
            }
        }
    }

    /// <summary>Paired peers (one to many: one WB may be paired with several controllers at once).</summary>
    public string[] PairedNodes { get { lock (_lock) return _peers.Keys.ToArray(); } }

    /// <summary>Old-interface compatibility: the first paired peer.</summary>
    public string? PairedNode { get { lock (_lock) return _peers.Count == 0 ? null : _peers.Keys.First(); } }

    /// <summary>Old-interface compatibility: the grants of all paired peers combined.</summary>
    public ToolGrant Grants
    {
        get
        {
            lock (_lock)
                return new ToolGrant(_peers.Values.SelectMany(p => p.Grants.Tools).Distinct().ToArray());
        }
    }

    public bool IsPaired(string node) { lock (_lock) return _peers.ContainsKey(node); }

    /// <summary>Find a peer by name (old-style pairing).</summary>
    public GatePeer? FindPeerByNode(string node) { lock (_lock) return _peers.TryGetValue(node, out var p) ? p : null; }

    /// <summary>Find a peer by public key fingerprint (new style: the key decides; name and IP play no part).</summary>
    public GatePeer? FindPeerByKeyId(string keyId)
    {
        if (string.IsNullOrEmpty(keyId)) return null;
        lock (_lock) return _peers.Values.FirstOrDefault(p => string.Equals(p.KeyId, keyId, StringComparison.Ordinal));
    }

    public PairingSession BeginPairing(TimeSpan? ttl = null)
    {
        lock (_lock)
        {
            _state = GateState.AwaitingPairing;
            _pending = new PairingSession(ttl ?? PairingSession.DefaultTtl);
            return _pending;
        }
    }

    public PairingResult AcceptCode(string fromNode, string code, string? keyId = null, string? publicKeyPem = null)
    {
        lock (_lock)
        {
            if (_state != GateState.AwaitingPairing || _pending is null)
                return PairingResult.Rejected;

            var r = _pending.TryAccept(code);
            if (r == PairingResult.Accepted)
            {
                // One to many: add a peer without replacing existing ones; a new peer is closed by default until the gate opens here
                _peers[fromNode] = new GatePeer
                {
                    Node = fromNode,
                    KeyId = keyId ?? "",
                    PublicKeyPem = publicKeyPem ?? "",
                };
                _state = GateState.PairedButClosed;
                _pending = null;
            }
            else if (r is PairingResult.Expired or PairingResult.LockedOut)
            {
                _pending = null;
                _state = _peers.Count > 0 ? GateState.PairedButClosed : GateState.Unpaired;
            }
            return r;
        }
    }

    /// <summary>Open the gate: node empty = open for all paired peers; node given = only that one.</summary>
    public void Open(ToolGrant grants, string? node = null)
    {
        lock (_lock)
        {
            if (_peers.Count == 0) throw new InvalidOperationException(FaceText.F("current state is {0}; cannot open", State));
            if (node is null)
            {
                foreach (var p in _peers.Values) { p.Grants = grants; p.Open = true; }
            }
            else
            {
                if (!_peers.TryGetValue(node, out var p)) throw new InvalidOperationException(FaceText.F("peer {0} is not paired", node));
                p.Grants = grants; p.Open = true;
            }
        }
    }

    /// <summary>Close the gate: node empty = close all.</summary>
    public void Close(string? node = null)
    {
        lock (_lock)
        {
            if (node is null) { foreach (var p in _peers.Values) p.Open = false; }
            else if (_peers.TryGetValue(node, out var p)) p.Open = false;
        }
    }

    /// <summary>Revoke: node empty = revoke all (back to Revoked); node given = only that one.</summary>
    public void Revoke(string? node = null)
    {
        lock (_lock)
        {
            if (node is null)
            {
                _peers.Clear();
                _pending = null;
                _state = GateState.Revoked;
            }
            else
            {
                _peers.Remove(node);
                if (_peers.Count == 0) _state = GateState.Revoked;
            }
        }
    }

    /// <summary>Whether a tool is usable: any paired peer with an open gate + the tool on its grant list.</summary>
    public bool AllowsTool(string tool)
    {
        lock (_lock) return _peers.Values.Any(p => p.Open && p.Grants.Allows(tool));
    }

    /// <summary>Whether the given peer may use this tool.</summary>
    public bool AllowsTool(string node, string tool)
    {
        lock (_lock) return _peers.TryGetValue(node, out var p) && p.Open && p.Grants.Allows(tool);
    }

    /// <summary>Written when serve starts: the window shows "listening on address:port" from it.</summary>
    public void MarkServing(string at)
    {
        lock (_lock) { _servingAt = at; _servingSince = DateTimeOffset.Now; }
    }

    /// <summary>Cleared when serve stops.</summary>
    public void ClearServing()
    {
        lock (_lock) { _servingAt = null; _servingSince = null; }
    }

    /// <summary>Service run info (for the window and status).</summary>
    public (string? At, DateTimeOffset? Since) Serving()
    {
        lock (_lock) return (_servingAt, _servingSince);
    }

    /// <summary>This instance's identity (WB-AGENT name + pairing code); empty when never set.</summary>
    public (string? Agent, string? Code) Identity()
    {
        lock (_lock) return (_agentName, _pairCode);
    }

    public string? AgentName { get { lock (_lock) return _agentName; } }
    public string? PairCode { get { lock (_lock) return _pairCode; } }

    /// <summary>Set this instance's identity (called by rtf serve --agent --code).</summary>
    public void SetIdentity(string agent, string? code)
    {
        lock (_lock) { _agentName = agent; _pairCode = code; }
    }

    /// <summary>Record one successful communication: which peer, when. Written to disk so a new session reads it at once.</summary>
    public void RecordSeen(string endpoint, DateTimeOffset at)
    {
        lock (_lock)
        {
            _peerEndpoint = endpoint;
            _lastSeenAt = at;
        }
    }

    /// <summary>
    /// Record the result of one tool call -- the core of "how far it got last time", which resuming relies on.
    /// When node is given and on the peer roster, it is also recorded in "that peer's own statistics" (one-to-many must tell who called).
    /// </summary>
    public void RecordCall(string tool, bool ok, string? errorCode, DateTimeOffset at, string? node = null)
    {
        lock (_lock)
        {
            _lastTool = tool;
            _lastOk = ok;
            _lastErrorCode = ok ? null : errorCode;
            _lastSeenAt = at;
            if (ok) _callCount++;

            if (node is not null && _peers.TryGetValue(node, out var peer))
            {
                peer.LastTool = tool;
                peer.LastOk = ok;
                peer.LastErrorCode = ok ? null : errorCode;
                peer.LastSeenAt = at.ToString("O");
                if (ok) peer.CallCount++;
            }
        }
    }

    /// <summary>Each peer's own call statistics (for the command line and the window).</summary>
    public (string Node, long Calls, string? LastTool, bool LastOk, string? LastError)[] PeerStats()
    {
        lock (_lock)
            return _peers.Values
                .Select(p => (p.Node, p.CallCount, p.LastTool, p.LastOk, p.LastErrorCode))
                .ToArray();
    }

    /// <summary>Working-condition snapshot (read-only, for the command line to report).</summary>
    public WorkStatus WorkStatus()
    {
        lock (_lock)
            return new WorkStatus(_peerEndpoint, _lastSeenAt, _lastTool, _lastOk, _lastErrorCode, _callCount);
    }

    public GateSnapshot Snapshot()
    {
        lock (_lock)
        {
            return new GateSnapshot
            {
                State = _state.ToString(),
                PairedNode = PairedNode,
                Grants = GrantDto.From(Grants),
                PairedPeers = _peers.Values.Select(p => new PairedPeerDto
                {
                    Node = p.Node,
                    KeyId = p.KeyId,
                    PublicKeyPem = p.PublicKeyPem,
                    Open = p.Open,
                    Grants = GrantDto.From(p.Grants),
                    CallCount = p.CallCount,
                    LastTool = p.LastTool,
                    LastOk = p.LastOk,
                    LastErrorCode = p.LastErrorCode,
                    LastSeenAt = p.LastSeenAt,
                }).ToArray(),
                PendingCode = _pending?.Code,
                PendingExpiresAt = _pending?.ExpiresAt.ToString("O"),
                PendingAttemptsLeft = _pending?.AttemptsLeft ?? 0,
                PeerEndpoint = _peerEndpoint,
                LastSeenAt = _lastSeenAt?.ToString("O"),
                LastTool = _lastTool,
                LastOk = _lastOk,
                LastErrorCode = _lastErrorCode,
                CallCount = _callCount,
                ServingAt = _servingAt,
                ServingSince = _servingSince?.ToString("O"),
                AgentName = _agentName,
                PairCode = _pairCode,
            };
        }
    }

    public static RemoteGate FromSnapshot(GateSnapshot s)
    {
        var g = new RemoteGate();
        if (Enum.TryParse<GateState>(s.State, out var state)) g._state = state;
        if (s.PairedPeers.Length > 0)
        {
            foreach (var p in s.PairedPeers)
                if (!string.IsNullOrEmpty(p.Node))
                    g._peers[p.Node] = new GatePeer
                    {
                        Node = p.Node, KeyId = p.KeyId ?? "", PublicKeyPem = p.PublicKeyPem ?? "",
                        Open = p.Open, Grants = p.Grants.ToGrant(),
                        CallCount = p.CallCount, LastTool = p.LastTool, LastOk = p.LastOk,
                        LastErrorCode = p.LastErrorCode, LastSeenAt = p.LastSeenAt,
                    };
        }
        else if (!string.IsNullOrEmpty(s.PairedNode))
        {
            // Old state file (one to one): fold that peer in
            g._peers[s.PairedNode!] = new GatePeer
            {
                Node = s.PairedNode!,
                Open = s.State == nameof(GateState.PairedOpen),
                Grants = s.Grants.ToGrant(),
            };
        }

        if (!string.IsNullOrEmpty(s.PendingCode)
            && DateTimeOffset.TryParse(s.PendingExpiresAt, out var exp))
        {
            g._pending = new PairingSession(s.PendingCode!, exp, s.PendingAttemptsLeft);
        }

        g._peerEndpoint = s.PeerEndpoint;
        g._lastSeenAt = DateTimeOffset.TryParse(s.LastSeenAt, out var seen) ? seen : null;
        g._lastTool = s.LastTool;
        g._lastOk = s.LastOk;
        g._lastErrorCode = s.LastErrorCode;
        g._callCount = s.CallCount;
        g._servingAt = s.ServingAt;
        g._servingSince = DateTimeOffset.TryParse(s.ServingSince, out var sv) ? sv : null;
        g._agentName = s.AgentName;
        g._pairCode = s.PairCode;
        return g;
    }
}

/// <summary>Read-only snapshot of the working condition, for the command line to report "how far it got last time".</summary>
public sealed record WorkStatus(
    string? PeerEndpoint,
    DateTimeOffset? LastSeenAt,
    string? LastTool,
    bool LastOk,
    string? LastErrorCode,
    long CallCount);
