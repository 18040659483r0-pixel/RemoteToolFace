using System.Xml.Serialization;

namespace RemoteToolFace;

/// <summary>
/// Cross-machine message envelope. The channel only carries it and interprets nothing -- interpretation belongs to RemoteToolFace.
/// Payload holds the XML string of a sub-structure chosen by Kind.
/// </summary>
[XmlRoot("Envelope")]
public sealed class Envelope
{
    [XmlAttribute("version")]
    public string Version { get; set; } = "1";

    [XmlElement("Id")]
    public string Id { get; set; } = "";

    [XmlElement("Kind")]
    public string Kind { get; set; } = "";

    [XmlElement("From")]
    public string From { get; set; } = "";

    [XmlElement("To")]
    public string To { get; set; } = "";

    [XmlElement("Time")]
    public string Time { get; set; } = "";

    [XmlElement("Payload")]
    public string Payload { get; set; } = "";

    [XmlElement("Agent")]
    public string Agent { get; set; } = "";

    [XmlElement("Code")]
    public string Code { get; set; } = "";

    /// <summary>Target local WB instance name: when several instances share one skill on a computer, this routes to that instance's endpoint.</summary>
    [XmlElement("Instance")]
    public string Instance { get; set; } = "";

    /// <summary>The sender's long-term signing key fingerprint (identity id). Empty = old unsigned envelope.</summary>
    [XmlElement("KeyId")]
    public string KeyId { get; set; } = "";

    /// <summary>The sender's public key PEM (handed over at pairing so the peer can verify signatures).</summary>
    [XmlElement("PubKey")]
    public string PubKey { get; set; } = "";

    /// <summary>Signature timestamp (Unix seconds).</summary>
    [XmlElement("Timestamp")]
    public string Timestamp { get; set; } = "";

    /// <summary>One-time random string.</summary>
    [XmlElement("Nonce")]
    public string Nonce { get; set; } = "";

    /// <summary>RSA-SHA256 signature (Base64) over the Canonical text below.</summary>
    [XmlElement("Signature")]
    public string Signature { get; set; } = "";

    public static class Kinds
    {
        public const string Handshake = "handshake";
        public const string Pair = "pair";
        public const string Request = "request";
        public const string Response = "response";
        public const string Event = "event";

        /// <summary>Side-effect-free probe: asks only "are you there, what platform" and never runs any tool.</summary>
        public const string Ping = "ping";
    }

    public static Envelope New(string kind, string from, string to, string payload)
        => new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Kind = kind,
            From = from,
            To = to,
            Time = DateTimeOffset.UtcNow.ToString("O"),
            Payload = payload,
        };

    /// <summary>A shallow copy: used to replace the source name with "the name recorded at pairing" after the signature checks out, without changing the original message
    /// (if the original were changed, the signature field would no longer match it, and a later replay would be misread as "signature tampered" instead of "replay").</summary>
    public Envelope Clone() => (Envelope)MemberwiseClone();

    public string Serialize()
    {
        var ser = new XmlSerializer(typeof(Envelope));
        using var w = new StringWriter();
        ser.Serialize(w, this);
        return w.ToString();
    }

    public static Envelope Parse(string xml)
    {
        var ser = new XmlSerializer(typeof(Envelope));
        using var r = new StringReader(xml);
        return (Envelope?)ser.Deserialize(r) ?? throw new InvalidOperationException(FaceText.T("envelope parse failed"));
    }
}
