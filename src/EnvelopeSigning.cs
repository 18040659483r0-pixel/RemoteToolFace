using SecureLink;

namespace RemoteToolFace;

/// <summary>
/// 信封签名与验签（走 CryptoAuth.RsaSha256 组件）。
/// 身份 = 公钥指纹（KeyId）；机器名 / IP 只当标签。换了网、改了名，只要钥匙对得上就认。
/// </summary>
public static class EnvelopeSigning
{
    /// <summary>待签原文：信封里与签名无关的字段，按固定顺序拼成一行。</summary>
    public static string Canonical(Envelope e)
        => string.Join("\n", e.Kind, e.Id, e.From, e.To, e.Time, e.Agent, e.Code, e.Instance, e.Payload);

    /// <summary>给信封签名（填 KeyId / Nonce / Timestamp / Signature）。</summary>
    public static void Sign(Envelope e, LocalSigningKey key)
    {
        var raw = Canonical(e);
        var se = key.Sign(raw);
        e.KeyId = se.ClientId;
        e.Nonce = se.Nonce;
        e.Timestamp = se.Timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture);
        e.Signature = se.SignatureBase64;
    }

    /// <summary>按已登记的公钥验签（含时间窗与防重放，由组件负责）。</summary>
    public static CryptoAuth.RsaSha256.Models.VerificationResult Verify(Envelope e, string publicKeyPem)
    {
        if (string.IsNullOrEmpty(e.KeyId) || string.IsNullOrEmpty(e.Signature))
            return CryptoAuth.RsaSha256.Models.VerificationResult.Fail(
                CryptoAuth.RsaSha256.Models.VerificationFailureReason.MissingRequiredFields, "信封未签名");
        if (!long.TryParse(e.Timestamp, out var ts))
            return CryptoAuth.RsaSha256.Models.VerificationResult.Fail(
                CryptoAuth.RsaSha256.Models.VerificationFailureReason.MissingRequiredFields, "时间戳不合法");
        return LinkSigning.Verify(e.KeyId, publicKeyPem, Canonical(e), ts, e.Nonce, e.Signature);
    }

    /// <summary>本机签名钥匙：默认与 gate.xml 同目录的 signing.key；环境变量 RTF_SIGNING_KEY 可改。</summary>
    public static string SigningKeyPathFor(string storePath)
    {
        var env = Environment.GetEnvironmentVariable("RTF_SIGNING_KEY");
        if (!string.IsNullOrEmpty(env)) return env;
        var dir = Path.GetDirectoryName(storePath) ?? ".";
        return Path.Combine(dir, "signing.key");
    }

    public static LocalSigningKey LoadLocalKey(string storePath)
        => LocalSigningKey.LoadOrCreate(SigningKeyPathFor(storePath));
}
