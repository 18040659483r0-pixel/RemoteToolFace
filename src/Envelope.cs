using System.Xml.Serialization;

namespace RemoteToolFace;

/// <summary>
/// 跨机消息信封。通道只搬它，不解释内容 —— 解释权在 RemoteToolFace。
/// Payload 里装的是按 Kind 决定的子结构 XML 字符串。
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

    /// <summary>本机目标 WB 实例名：同一台电脑上多个实例共用一份技能时，靠它路由到那个实例的端点。</summary>
    [XmlElement("Instance")]
    public string Instance { get; set; } = "";

    /// <summary>发方长期签名钥匙的公钥指纹（身份号）。空 = 旧版未签名信封。</summary>
    [XmlElement("KeyId")]
    public string KeyId { get; set; } = "";

    /// <summary>发方公钥 PEM（配对时交出，供对方验签）。</summary>
    [XmlElement("PubKey")]
    public string PubKey { get; set; } = "";

    /// <summary>签名时间戳（Unix 秒）。</summary>
    [XmlElement("Timestamp")]
    public string Timestamp { get; set; } = "";

    /// <summary>一次性随机串。</summary>
    [XmlElement("Nonce")]
    public string Nonce { get; set; } = "";

    /// <summary>RSA-SHA256 签名（Base64），签的是下面 Canonical 那段原文。</summary>
    [XmlElement("Signature")]
    public string Signature { get; set; } = "";

    public static class Kinds
    {
        public const string Handshake = "handshake";
        public const string Pair = "pair";
        public const string Request = "request";
        public const string Response = "response";
        public const string Event = "event";

        /// <summary>无副作用探询：只问「你在不在、什么平台」，绝不执行任何工具。</summary>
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

    /// <summary>浅拷贝一份：用于验签通过后把来源名换成「配对时记的名字」，而不改动原报文
    /// （原报文若被改，签名字段与原文对不上，下次重放就会被误判成「签名被改」而不是「重放」）。</summary>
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
        return (Envelope?)ser.Deserialize(r) ?? throw new InvalidOperationException("信封解析失败");
    }
}
