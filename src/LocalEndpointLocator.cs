namespace RemoteToolFace;

/// <summary>
/// Locating the local WB runtime's tool-face endpoint (new WB layout since 2026-12-16).
///
/// New WB (v1.3.3.00+):
///   · the endpoint is no longer pre-created or fixed in HOME;
///   · entering controlled mode with an instance name <c>remote_control_mode{state:on,instance:<name>}</c>
///     creates <c><instance config directory>/state/remote-tool/face-<name>.sock</c> on the spot (with .token / .xml / .audit.log of the same name);
///   · instance config directory = where config.xml lives; state root = the state/ under it;
///   · leaving controlled mode ⇒ the endpoint stops on the spot and its file is removed;
///   · the --instance argument / WB_INSTANCE environment variable was withdrawn.
/// Old WB (≤ 1.3.2.x) endpoint is fixed at ~/.agentruntime/remote-tool/face.sock (only one HOME per instance keeps them apart).
///
/// Candidate enumeration for "find the endpoint by name" lives here: rtf attach and the default client both ask this one place,
/// never two copies of path building (two copies eventually diverge).
/// </summary>
public static class LocalEndpointLocator
{
    public const string RemoteToolDirName = "remote-tool";
    public const string StateDirName = "state";
    public const string LegacyHomeDirName = ".agentruntime";

    /// <summary>Safe form of an instance name: only letters / digits / <c>. _ -</c> are kept, everything else becomes <c>_</c>; a name of dots alone is replaced too.
    /// Matches WB's endpoint naming (<c>face-<SafeName(name)>.sock</c>).</summary>
    public static string SafeName(string? name)
    {
        var raw = (name ?? string.Empty).Trim();
        if (raw.Length == 0)
            throw new ArgumentException(FaceText.T("instance name cannot be empty (endpoint files are named by it: face-<name>.sock)."), nameof(name));

        if (raw is "." or "..")
            raw = raw.Replace('.', '_');

        var chars = raw.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            if (!(char.IsLetterOrDigit(c) || c is '.' or '_' or '-'))
                chars[i] = '_';
        }

        return new string(chars);
    }

    /// <summary>The token file path with the same name in the same directory as an endpoint: face-<name>.sock → face-<name>.token.</summary>
    public static string TokenPathFor(string socketPath)
        => Path.Combine(Path.GetDirectoryName(socketPath) ?? ".",
            Path.GetFileNameWithoutExtension(socketPath) + ".token");

    /// <summary>Default endpoint directory (used without an instance name): RTF_FACE_DIR → current dir state/remote-tool → current dir remote-tool → old HOME.</summary>
    public static IReadOnlyList<string> DefaultDirectories()
    {
        var dirs = new List<string>();

        var envDir = Environment.GetEnvironmentVariable("RTF_FACE_DIR");
        if (!string.IsNullOrWhiteSpace(envDir))
            dirs.Add(envDir!);

        var cwd = Environment.CurrentDirectory;
        dirs.Add(Path.Combine(cwd, StateDirName, RemoteToolDirName));
        dirs.Add(Path.Combine(cwd, RemoteToolDirName));

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home))
            dirs.Add(Path.Combine(home, LegacyHomeDirName, RemoteToolDirName));

        return dirs;
    }

    /// <summary>
    /// List candidate endpoint paths by instance name (in priority order).
    /// directoryHint may be: the instance's config directory (with config.xml), its state directory, or the remote-tool directory itself.
    /// Without it: RTF_FACE_DIR → current dir state/remote-tool → current dir remote-tool → old ~/.agentruntime/remote-tool.
    /// </summary>
    public static IReadOnlyList<string> CandidateSockets(string instanceName, string? directoryHint = null)
    {
        var safe = SafeName(instanceName);
        var dirs = CandidateDirectories(directoryHint);

        var candidates = new List<string>();
        foreach (var dir in dirs)
        {
                        candidates.Add(Path.Combine(dir, "face-" + safe + ".sock")); // new layout: by instance name
                        candidates.Add(Path.Combine(dir, safe, "face.sock"));        // old roster shape
            candidates.Add(Path.Combine(dir, safe + ".sock"));
        }

        // old default endpoint face.sock: a fallback only when a directory hint is given (the hint is then that instance's directory).
        if (!string.IsNullOrWhiteSpace(directoryHint))
            foreach (var dir in dirs)
                candidates.Add(Path.Combine(dir, "face.sock"));

        return candidates.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Candidate directories (in priority order).</summary>
    public static IReadOnlyList<string> CandidateDirectories(string? directoryHint)
    {
        if (string.IsNullOrWhiteSpace(directoryHint))
            return DefaultDirectories();

        var hint = Path.GetFullPath(directoryHint!.Trim().Trim('"'));

        return new List<string>
        {
                        Path.Combine(hint, StateDirName, RemoteToolDirName),   // config directory (where config.xml lives)
                        Path.Combine(hint, RemoteToolDirName),                 // state directory
                        Path.Combine(hint, LegacyHomeDirName, RemoteToolDirName), // old HOME
                        hint,                                                  // the remote-tool directory itself
        };
    }

    /// <summary>
    /// Find an endpoint that "already exists": a given filePath is used directly (allowed not to exist; the caller decides whether to tolerate that);
    /// otherwise the first existing candidate in order is taken.
    /// </summary>
    public static string? FindExistingSocket(string instanceName, string? directoryHint, out IReadOnlyList<string> tried)
    {
        tried = CandidateSockets(instanceName, directoryHint);
        return tried.FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Given a hint path, derive the endpoint path that will "appear" under the new layout (so it can be pre-registered before controlled mode):
    /// the hint may be the config directory / state directory / remote-tool directory; the first candidate is taken.
    /// </summary>
    public static string ExpectedSocket(string instanceName, string directoryHint)
        => CandidateSockets(instanceName, directoryHint)[0];
}
