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
