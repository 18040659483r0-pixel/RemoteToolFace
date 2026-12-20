using SecureLink;

namespace RemoteToolFace;

/// <summary>
/// Envelope signing and verification (via the CryptoAuth.RsaSha256 component).
/// Identity = public key fingerprint (KeyId); machine name / IP are only labels. Change the network or the name and the key still identifies.
/// </summary>
public static class EnvelopeSigning
{
    /// <summary>The text to sign: the envelope fields unrelated to the signature, joined into one line in fixed order.</summary>
    public static string Canonical(Envelope e)
        => string.Join("\n", e.Kind, e.Id, e.From, e.To, e.Time, e.Agent, e.Code, e.Instance, e.Payload);

    /// <summary>Sign the envelope (fills KeyId / Nonce / Timestamp / Signature).</summary>
    public static void Sign(Envelope e, LocalSigningKey key)
    {
        var raw = Canonical(e);
        var se = key.Sign(raw);
        e.KeyId = se.ClientId;
        e.Nonce = se.Nonce;
        e.Timestamp = se.Timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture);
        e.Signature = se.SignatureBase64;
    }

    /// <summary>Verify against a registered public key (time window and replay protection handled by the component).</summary>
    public static CryptoAuth.RsaSha256.Models.VerificationResult Verify(Envelope e, string publicKeyPem)
    {
        if (string.IsNullOrEmpty(e.KeyId) || string.IsNullOrEmpty(e.Signature))
            return CryptoAuth.RsaSha256.Models.VerificationResult.Fail(
                CryptoAuth.RsaSha256.Models.VerificationFailureReason.MissingRequiredFields, FaceText.T("envelope is not signed"));
        if (!long.TryParse(e.Timestamp, out var ts))
            return CryptoAuth.RsaSha256.Models.VerificationResult.Fail(
                CryptoAuth.RsaSha256.Models.VerificationFailureReason.MissingRequiredFields, FaceText.T("timestamp is not valid"));
        return LinkSigning.Verify(e.KeyId, publicKeyPem, Canonical(e), ts, e.Nonce, e.Signature);
    }

    /// <summary>This machine's signing key: signing.key next to gate.xml by default; RTF_SIGNING_KEY overrides it.</summary>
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
