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
public sealed class RemoteGate
{
    private readonly object _lock = new();
    private GateState _state = GateState.Unpaired;
    private string? _pairedNode;
    private PairingSession? _pending;
    private ToolGrant _grants = ToolGrant.None;

    // 跨 session 续连用的工作状况（只在内存里，Snapshot 时随状态落盘）
    private string? _peerEndpoint;
    private DateTimeOffset? _lastSeenAt;
    private string? _lastTool;
    private bool _lastOk;
    private string? _lastErrorCode;
    private long _callCount;
    private string? _servingAt;
    private DateTimeOffset? _servingSince;

    public GateState State { get { lock (_lock) return _state; } }
    public string? PairedNode { get { lock (_lock) return _pairedNode; } }
    public ToolGrant Grants { get { lock (_lock) return _grants; } }

    public PairingSession BeginPairing(TimeSpan? ttl = null)
    {
        lock (_lock)
        {
            _state = GateState.AwaitingPairing;
            _pending = new PairingSession(ttl ?? PairingSession.DefaultTtl);
            return _pending;
        }
    }

    public PairingResult AcceptCode(string fromNode, string code)
    {
        lock (_lock)
        {
            if (_state != GateState.AwaitingPairing || _pending is null)
                return PairingResult.Rejected;

            var r = _pending.TryAccept(code);
            if (r == PairingResult.Accepted)
            {
                _pairedNode = fromNode;
                _state = GateState.PairedButClosed;
                _pending = null;
            }
            else if (r is PairingResult.Expired or PairingResult.LockedOut)
            {
                _pending = null;
                _state = GateState.Unpaired;
            }
            return r;
        }
    }

    public void Open(ToolGrant grants)
    {
        lock (_lock)
        {
            if (_state != GateState.PairedButClosed)
                throw new InvalidOperationException($"当前 {_state}，不能打开");
            _grants = grants;
            _state = GateState.PairedOpen;
        }
    }

    public void Close()
    {
        lock (_lock)
        {
            if (_state == GateState.PairedOpen) _state = GateState.PairedButClosed;
        }
    }

    public void Revoke()
    {
        lock (_lock)
        {
            _pairedNode = null;
            _grants = ToolGrant.None;
            _pending = null;
            _state = GateState.Revoked;
        }
    }

    /// <summary>
    /// 某个工具能不能用：已开 + 在授权清单里。
    /// 这里只判「这个对端有没有资格用这个工具」，
    /// 「这个工具能不能碰这个路径」由 runtime 判 —— 一处实现，不分叉。
    /// </summary>
    public bool AllowsTool(string tool)
    {
        lock (_lock) return _state == GateState.PairedOpen && _grants.Allows(tool);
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

    /// <summary>记录一次成功通信：对端是谁、什么时候。写盘后新 session 立刻可读。</summary>
    public void RecordSeen(string endpoint, DateTimeOffset at)
    {
        lock (_lock)
        {
            _peerEndpoint = endpoint;
            _lastSeenAt = at;
        }
    }

    /// <summary>记录一次工具调用的结果 —— 这是「上次做到哪」的核心，续连靠它。</summary>
    public void RecordCall(string tool, bool ok, string? errorCode, DateTimeOffset at)
    {
        lock (_lock)
        {
            _lastTool = tool;
            _lastOk = ok;
            _lastErrorCode = ok ? null : errorCode;
            _lastSeenAt = at;
            if (ok) _callCount++;
        }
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
                PairedNode = _pairedNode,
                Grants = GrantDto.From(_grants),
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
            };
        }
    }

    public static RemoteGate FromSnapshot(GateSnapshot s)
    {
        var g = new RemoteGate();
        if (Enum.TryParse<GateState>(s.State, out var state)) g._state = state;
        g._pairedNode = s.PairedNode;
        g._grants = s.Grants.ToGrant();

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
