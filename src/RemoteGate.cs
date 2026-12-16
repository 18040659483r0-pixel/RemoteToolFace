namespace RemoteToolFace;

/// <summary>
/// 接管状态。默认 Unpaired —— 任何请求一律拒绝。
/// 只有在本机（B 侧）亲手操作才能从 PairedButClosed 走到 PairedOpen。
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
/// 工具授权：这张表回答「这个对端能用哪些工具」。
///
/// 用 WB 的真实工具名（read / write / exec / web_fetch …），不自造分类名。
/// 为什么不用「五个布尔」：WB 的工具会变，每加一个就要改结构；
/// 更要紧的是，自造分类（比如把五个网络工具合成一个 Network）
/// 会让远端以为真有一个叫 network 的工具 —— 沟通成本高，还容易误导。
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
        => _tools.Count == 0 ? "(无)" : string.Join(" · ", _tools.OrderBy(x => x, StringComparer.Ordinal));
}

/// <summary>
/// WB 登记在案的工具名（与 runtime 的 ToolNames 一一对应）。
/// 这里只做「名字备查」与「命令行提示」，判定权仍在 runtime：
/// 它会拒绝未登记的名字（UNKNOWN_TOOL）与外露清单外的名字（TOOL_NOT_EXPOSED）。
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

    /// <summary>runtime 真正对外露的那十个（与它的 ExposedTools 保持一致）。</summary>
    public static readonly string[] ExposedByRuntime =
    [
        "read", "list", "write", "edit", "exec",
        "web_fetch", "web_search", "http_request", "web_download", "web_search_extract",
    ];
}

/// <summary>
/// 三道闸合在一起的总管：
/// ① 配对（谁）—— BeginPairing / AcceptCode
/// ② 工具授权（能用哪几个工具）—— Open(grants)
/// ③ 执行范围（碰得到哪些目录 / 命令）—— 由 runtime 判，本层不管
/// </summary>
/// <summary>一个已配对的对端：自己的授权、自己的开关（一对多）。</summary>
public sealed class GatePeer
{
    public string Node { get; init; } = "";
    public ToolGrant Grants { get; set; } = ToolGrant.None;
    public bool Open { get; set; }

    /// <summary>对端长期钥匙的公钥指纹（配对时交来；空 = 旧式按名字配对）。</summary>
    public string KeyId { get; set; } = "";

    /// <summary>对端公钥 PEM —— 验签用，公开信息。</summary>
    public string PublicKeyPem { get; set; } = "";

    // 按对端各自的调用统计（谁调了几次 · 最近用什么工具 · 成没成）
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

    // 跨 session 续连用的工作状况（只在内存里，Snapshot 时随状态落盘）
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

    /// <summary>已配对的对端（一对多：一台 WB 可同时被多个控制端配对）。</summary>
    public string[] PairedNodes { get { lock (_lock) return _peers.Keys.ToArray(); } }

    /// <summary>兼容旧接口：第一个已配对端。</summary>
    public string? PairedNode { get { lock (_lock) return _peers.Count == 0 ? null : _peers.Keys.First(); } }

    /// <summary>兼容旧接口：所有已配对端的授权合并。</summary>
    public ToolGrant Grants
    {
        get
        {
            lock (_lock)
                return new ToolGrant(_peers.Values.SelectMany(p => p.Grants.Tools).Distinct().ToArray());
        }
    }

    public bool IsPaired(string node) { lock (_lock) return _peers.ContainsKey(node); }

    /// <summary>按名字找对端（旧式配对）。</summary>
    public GatePeer? FindPeerByNode(string node) { lock (_lock) return _peers.TryGetValue(node, out var p) ? p : null; }

    /// <summary>按公钥指纹找对端（新式：钥匙说了算，名字/IP 都不参与）。</summary>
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
                // 一对多：新增对端，不再顶掉已有对端；新对端默认关着，等本机开闸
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

    /// <summary>开闸：node 为空 = 对全部已配对端开闸；给 node = 只开那一个。</summary>
    public void Open(ToolGrant grants, string? node = null)
    {
        lock (_lock)
        {
            if (_peers.Count == 0) throw new InvalidOperationException($"当前 {State}，不能打开");
            if (node is null)
            {
                foreach (var p in _peers.Values) { p.Grants = grants; p.Open = true; }
            }
            else
            {
                if (!_peers.TryGetValue(node, out var p)) throw new InvalidOperationException($"对端 {node} 未配对");
                p.Grants = grants; p.Open = true;
            }
        }
    }

    /// <summary>关闸：node 为空 = 全部关。</summary>
    public void Close(string? node = null)
    {
        lock (_lock)
        {
            if (node is null) { foreach (var p in _peers.Values) p.Open = false; }
            else if (_peers.TryGetValue(node, out var p)) p.Open = false;
        }
    }

    /// <summary>撤销：node 为空 = 全部撤销（回到 Revoked）；给 node = 只撤那一个。</summary>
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

    /// <summary>某个工具能不能用：任一已配对端已开闸 + 在授权清单里。</summary>
    public bool AllowsTool(string tool)
    {
        lock (_lock) return _peers.Values.Any(p => p.Open && p.Grants.Allows(tool));
    }

    /// <summary>指定对端能不能用这个工具。</summary>
    public bool AllowsTool(string node, string tool)
    {
        lock (_lock) return _peers.TryGetValue(node, out var p) && p.Open && p.Grants.Allows(tool);
    }

    /// <summary>serve 启动时写入：窗口据此显示「正在监听 地址:端口」。</summary>
    public void MarkServing(string at)
    {
        lock (_lock) { _servingAt = at; _servingSince = DateTimeOffset.Now; }
    }

    /// <summary>serve 停止时清除。</summary>
    public void ClearServing()
    {
        lock (_lock) { _servingAt = null; _servingSince = null; }
    }

    /// <summary>服务运行信息（窗口与 status 用）。</summary>
    public (string? At, DateTimeOffset? Since) Serving()
    {
        lock (_lock) return (_servingAt, _servingSince);
    }

    /// <summary>本实例身份（WB-AGENT 名称 + 配对码）；未设过为空。</summary>
    public (string? Agent, string? Code) Identity()
    {
        lock (_lock) return (_agentName, _pairCode);
    }

    public string? AgentName { get { lock (_lock) return _agentName; } }
    public string? PairCode { get { lock (_lock) return _pairCode; } }

    /// <summary>设定本实例身份（rtf serve --agent --code 调）。</summary>
    public void SetIdentity(string agent, string? code)
    {
        lock (_lock) { _agentName = agent; _pairCode = code; }
    }

    /// <summary>记录一次成功通信：对端是谁、什么时候。写盘后新 session 立刻可读。</summary>
    public void RecordSeen(string endpoint, DateTimeOffset at)
    {
        lock (_lock)
        {
            _peerEndpoint = endpoint;
            _lastSeenAt = at;
        }
    }

    /// <summary>
    /// 记录一次工具调用的结果 —— 这是「上次做到哪」的核心，续连靠它。
    /// node 给了且在对端名册里时，同时记进「这个对端自己的统计」（一对多要分得清是谁调的）。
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

    /// <summary>每个对端各自的调用统计（供命令行与窗口展示）。</summary>
    public (string Node, long Calls, string? LastTool, bool LastOk, string? LastError)[] PeerStats()
    {
        lock (_lock)
            return _peers.Values
                .Select(p => (p.Node, p.CallCount, p.LastTool, p.LastOk, p.LastErrorCode))
                .ToArray();
    }

    /// <summary>工作状况快照（只读，给命令行汇报用）。</summary>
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
            // 旧状态文件（一对一）：把那个对端折进来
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

/// <summary>工作状况的只读快照，供命令行汇报「上次做到哪」。</summary>
public sealed record WorkStatus(
    string? PeerEndpoint,
    DateTimeOffset? LastSeenAt,
    string? LastTool,
    bool LastOk,
    string? LastErrorCode,
    long CallCount);
