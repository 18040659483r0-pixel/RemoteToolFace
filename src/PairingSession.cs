namespace RemoteToolFace;

public enum PairingResult
{
    Accepted,
    Rejected,
    Expired,
    LockedOut,
}

/// <summary>
/// One pairing attempt. Bluetooth style: side B generates a 6-digit code, side A sends it back.
///
/// Point one: each CLI command is a separate process, so the code, expiry time and remaining attempts
/// must survive as a snapshot and be restored -- otherwise accept in a new process would always be refused after pair.
///
/// Point two: the default validity changed from 60 seconds to 15 minutes.
/// Bluetooth's 60 seconds assumes "two people face to face, coding in real time"; our channel is an asynchronous SVN round trip
/// (write board → commit → peer update → read → reply back), a single leg takes minutes --
/// a 60-second code always expires before the other side sees it; that is a mechanism-level conflict, not someone being unhelpful.
/// A longer validity does not weaken the security meaning: the guarantee "someone is in front of the controlled machine" comes from
/// "the code is generated locally on side B and typed into the channel by a person there", not from the time window;
/// the time window only blocks "the code is reused long after it leaked"; 15 minutes is enough.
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

    /// <summary>For restoring from a snapshot: code, expiry and remaining attempts all come from what was stored.</summary>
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