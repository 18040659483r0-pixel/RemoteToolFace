using System.Globalization;

namespace RemoteToolFace;

/// <summary>Interface language; independent of the language a conversation runs in. English is the default.</summary>
public enum FaceLanguage
{
    /// <summary>Default: English — the language every message is written in at the call site.</summary>
    En = 0,

    /// <summary>Chinese.</summary>
    Zh = 1,

    /// <summary>Japanese.</summary>
    Ja = 2,
}

/// <summary>
/// The one place every user-facing message of this project goes through.
/// <para>The code always carries the English text; <see cref="FaceTextTable"/> holds the Chinese and Japanese
/// translations, keyed by that English text. A message missing from the table falls back to English.</para>
/// <para>Selection order: <c>--lang</c> > environment variable <c>RTF_LANG</c> > English.</para>
/// </summary>
public static class FaceText
{
    /// <summary>Environment variable that selects the language for every process of this tool.</summary>
    public const string EnvironmentVariable = "RTF_LANG";

    /// <summary>Current language (one per process).</summary>
    public static FaceLanguage Language { get; private set; } = FaceLanguage.En;

    /// <summary>Language code as written to logs: en / zh / ja.</summary>
    public static string LangCode => Language switch
    {
        FaceLanguage.Zh => "zh",
        FaceLanguage.Ja => "ja",
        _ => "en",
    };

    /// <summary>Select a language from a code; an unknown code keeps the current one and returns false.</summary>
    public static bool Use(string? code)
    {
        switch ((code ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "en" or "en-us" or "english": Language = FaceLanguage.En; return true;
            case "zh" or "cn" or "zh-cn" or "zh-hans" or "chinese": Language = FaceLanguage.Zh; return true;
            case "ja" or "jp" or "ja-jp" or "japanese": Language = FaceLanguage.Ja; return true;
            default: return false;
        }
    }

    /// <summary>Apply the language named by the environment variable, when it is set (an explicit choice wins).</summary>
    public static void UseEnvironment()
    {
        if (Language != FaceLanguage.En) return;
        var v = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(v)) Use(v);
    }

    /// <summary>
    /// Apply the language chosen on the command line (--lang code or -l code) or by the environment
    /// variable, and return the arguments with that option removed.
    /// </summary>
    public static string[] TakeLanguage(string[] args)
    {
        var rest = new List<string>(args.Length);
        for (var i = 0; i != args.Length; i++)
        {
            if (args[i] is "--lang" or "-l")
            {
                if (i + 1 != args.Length)
                {
                    Use(args[i + 1]);
                    i++;
                    continue;
                }
            }
            rest.Add(args[i]);
        }
        UseEnvironment();
        return rest.ToArray();
    }

    /// <summary>Translate one message (English is the key; a message not in the table is returned as-is).</summary>
    public static string T(string en)
    {
        if (Language == FaceLanguage.En) return en;
        if (!Table.TryGetValue(en, out var row)) return en;
        return Language == FaceLanguage.Ja ? row.Ja : row.Zh;
    }

    /// <summary>Translate a message template and fill its arguments.</summary>
    public static string F(string en, params object?[] args) =>
        string.Format(CultureInfo.InvariantCulture, T(en), args);

    /// <summary>Every known message (used by the self-test to prove the table is complete).</summary>
    public static IReadOnlyCollection<string> Keys => Table.Keys;

    /// <summary>Whether the table has a translation for this message.</summary>
    public static bool Contains(string en) => Table.ContainsKey(en);

    private static readonly Dictionary<string, (string Zh, string Ja)> Table = FaceTextTable.Build();
}
