namespace RemoteToolFace;

public enum PairingResult
{
    Accepted,
    Rejected,
    Expired,
    LockedOut,
}

/// <summary>
/// 一次配对尝试。蓝牙式：B 侧生成 6 位短码、A 侧回送。
///
/// 关键点一：CLI 每条命令是独立进程，所以短码、过期时间、剩余机会
/// 必须能被拍成快照再恢复 —— 否则 pair 生成完，accept 在新进程里必然被拒。
///
/// 关键点二：默认有效期从 60 秒改成 15 分钟。
/// 蓝牙式 60 秒的前提是「两个人面对面、实时对码」；但我们的通道是 SVN 异步往返
/// （写板 → 提交 → 对端 update → 读到 → 再回），单程就要几分钟 ——
/// 60 秒的码在对方看到之前必然过期，这是机制层面的硬冲突，不是谁不配合。
/// 抬长有效期不削弱安全语义：「有人在被接管那台机器前」这个保证来自
/// 「短码由 B 侧本机生成、由本机的人写进通道」，不来自时间窗；
/// 时间窗只负责挡住「码泄露后被长期复用」，15 分钟足够。
/// </summary>
public sealed class PairingSession
{
    public const int MaxAttempts = 3;

    public static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(15);

    private readonly DateTimeOffset _expiresAt;
    private int _attemptsLeft;

    public string Code { get; }
    public DateTimeOffset ExpiresAt => _expiresAt;
    public int AttemptsLeft => _attemptsLeft;

    public PairingSession() : this(DefaultTtl) { }

    public PairingSession(TimeSpan ttl)
        : this(Random.Shared.Next(0, 1_000_000).ToString("D6"),
               DateTimeOffset.UtcNow + ttl,
               MaxAttempts)
    {
    }

    /// <summary>从快照恢复用：短码、过期时刻、剩余机会都按存下来的来。</summary>
    public PairingSession(string code, DateTimeOffset expiresAt, int attemptsLeft)
    {
        Code = code;
        _expiresAt = expiresAt;
        _attemptsLeft = attemptsLeft;
    }

    public PairingResult TryAccept(string candidate)
    {
        if (_attemptsLeft <= 0) return PairingResult.LockedOut;
        if (DateTimeOffset.UtcNow >= _expiresAt) return PairingResult.Expired;
        if (string.Equals(candidate, Code, StringComparison.Ordinal))
            return PairingResult.Accepted;
        _attemptsLeft--;
        return _attemptsLeft <= 0 ? PairingResult.LockedOut : PairingResult.Rejected;
    }
}