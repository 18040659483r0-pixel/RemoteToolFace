using System.Xml.Linq;

namespace RemoteToolFace;

/// <summary>
/// Message dispatch: receive an envelope → pass the two local gates → hand it to the runtime verbatim → seal the receipt back.
///
/// Division of responsibility (the core of this rework):
///   (1) identity gate: only the paired node may send requests (judged here)
///   (2) tool authorization gate: may this peer use this tool name (judged here)
///   (3) execution scope: is the path / command allowed (judged by the runtime -- only the executor knows its own bounds)
///
/// Why tool names are not translated: a peer sends WB's real tool names directly (read / exec / web_fetch …),
/// and this layer only checks "is it allowed", never mapping "category A to tool B".
/// A mapping layer, once it exists, misses tools added later -- and misses them silently.
/// </summary>
public static class Dispatch
{
    public static async Task<Envelope> HandleAsync(
        Envelope req, string storePath, IFaceClient? face = null,
        string? peerEndpoint = null, CancellationToken ct = default)
    {
        var gate = GateStore.Load(storePath);

        // Instance identity gate: when this instance has a WB-AGENT name, every non-probe request must carry the right name and pairing code.
        // When several WB instances run on one host, this connects to exactly "the one you want" instead of hitting another on that port.
        if (!string.IsNullOrEmpty(gate.AgentName) && req.Kind != Envelope.Kinds.Ping)
        {
            if (!string.Equals(req.Agent, gate.AgentName, StringComparison.Ordinal))
            {
                gate.RecordCall("(identity)", false, "AGENT_MISMATCH", DateTimeOffset.Now);
                SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolDenied,
                    subject: "(identity)", peer: req.From,
                    detail: FaceText.T("instance name mismatch: this instance ") + gate.AgentName + FaceText.T(", request asked for ") + req.Agent, ok: false);
                return Error(req, "AGENT_MISMATCH", FaceText.T("instance name mismatch: this instance ") + gate.AgentName + FaceText.T(", you are looking for ") + req.Agent);
            }
            if (!string.Equals(req.Code, gate.PairCode, StringComparison.Ordinal))
            {
                gate.RecordCall("(identity)", false, "BAD_CODE", DateTimeOffset.Now);
                SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolDenied,
                    subject: "(identity)", peer: req.From, detail: FaceText.T("pairing code mismatch"), ok: false);
                return Error(req, "BAD_CODE", FaceText.T("pairing code mismatch"));
            }
        }

        // (1b) signed identity (2026-12-17): when a request carries KeyId + Signature, it is identified by the "long-term key".
        // Why: once the machine name / IP changes, old name-based pairing no longer matches; with the key in charge, network or name changes do not matter.
        // Old unsigned requests still go through the name check below (backward compatible; removable once all four ends have re-paired).
        if (req.Kind != Envelope.Kinds.Pair && req.Kind != Envelope.Kinds.Ping
            && !string.IsNullOrEmpty(req.KeyId) && !string.IsNullOrEmpty(req.Signature))
        {
            var signedPeer = gate.FindPeerByKeyId(req.KeyId);
            if (signedPeer is null)
            {
                gate.RecordCall("(request)", false, "NOT_PAIRED", DateTimeOffset.Now);
                SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolDenied,
                    subject: "(request)", peer: req.KeyId, detail: FaceText.T("unpaired key"), ok: false);
                return Error(req, "NOT_PAIRED", FaceText.F("unpaired key: {0}", req.KeyId));
            }
            var vr = EnvelopeSigning.Verify(req, signedPeer.PublicKeyPem);
            if (!vr.IsValid)
            {
                var code = vr.FailureReason switch
                {
                    CryptoAuth.RsaSha256.Models.VerificationFailureReason.TimestampExpired => "STALE",
                    CryptoAuth.RsaSha256.Models.VerificationFailureReason.ReplayDetected => "REPLAY",
                    _ => "BAD_SIGNATURE",
                };
                gate.RecordCall("(request)", false, code, DateTimeOffset.Now);
                SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolDenied,
                    subject: "(request)", peer: signedPeer.Node, detail: code + ": " + vr.Message, ok: false);
                return Error(req, code, FaceText.F("signature verification failed ({0}): {1}", code, vr.Message));
            }
            // Signature valid ⇒ the caller is the owner of that key; downstream uses the name recorded at pairing.
            // Note: the copy is changed, not the original message -- the original stays as signed, so a replay is still recognized as a replay.
            var normalized = req.Clone();
            normalized.From = signedPeer.Node;
            req = normalized;
        }

        Envelope result;
        switch (req.Kind)
        {
            case Envelope.Kinds.Pair:
                result = HandlePair(req, gate, storePath);
                break;

            case Envelope.Kinds.Request:
            {
                // Routing: several WB instances on one computer share this skill -- the "target instance name" finds its own endpoint.
                // Without a name, the old behaviour applies (default endpoint); the single-instance usage is unchanged.
                IFaceClient target;
                if (face is not null) target = face;
                else if (!string.IsNullOrEmpty(req.Instance))
                {
                    var inst = InstanceRegistry.Find(storePath, req.Instance);
                    if (inst is null)
                        return Error(req, "UNKNOWN_INSTANCE",
                            FaceText.F("no WB instance named {0} is attached on this machine (rtf attach {0} first …)", req.Instance));
                    target = new RemoteFaceClient(inst.SocketPath, inst.TokenPath);
                }
                else target = new RemoteFaceClient();
                result = await HandleRequestAsync(req, gate, target, storePath, ct);
                break;
            }

            case Envelope.Kinds.Ping:
                // Probe: no side effects -- runs no tool, changes no gate state, does not re-pair.
                result = HandlePing(req, gate);
                break;

            default:
                return Error(req, "BAD_REQUEST", FaceText.F("unknown Kind: {0}", req.Kind));
        }

        // Record the working condition on disk: resuming across sessions relies on these fields (who, when, which tool, whether it worked)
        if (!string.IsNullOrEmpty(peerEndpoint))
            gate.RecordSeen(peerEndpoint!, DateTimeOffset.Now);
        GateStore.Save(storePath, gate);
        return result;
    }

    // The event log sits in the state file's directory: decided once, nowhere else records the path
    private static string EventPathOf(string storePath)
        => SecureLink.EventStore.DefaultPathFor(storePath);

    /// <summary>
    /// Reply with a Pong. 2026-12-06 · OC handover P0-2: a probe must have "no side effects".
    ///
    /// Why reply even when unpaired: a controller needs to know "is the peer switched on", which needs no trust relationship;
    /// but only insensitive information such as platform/version/protocol -- the authorization list is given only to an already paired peer,
    /// so passers-by cannot ask "which tools are enabled on this machine".
    /// </summary>
    private static Envelope HandlePing(Envelope req, RemoteGate gate)
    {
        var platform = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsMacOS() ? "macos"
            : OperatingSystem.IsLinux() ? "linux" : "unknown";
        var version = typeof(Dispatch).Assembly.GetName().Version?.ToString(3) ?? "?";

        var x = new XElement("Pong",
            new XElement("Platform", platform),
            new XElement("Version", version),
            new XElement("Protocol", "1"),
            new XElement("State", gate.State.ToString()));
        if (!string.IsNullOrEmpty(gate.AgentName)) x.Add(new XElement("Agent", gate.AgentName));

        // The authorization list goes only to a paired peer -- an unpaired one has no right to know which tools are enabled on this machine.
        if (gate.State is GateState.PairedOpen or GateState.PairedButClosed)
            x.Add(new XElement("Granted", gate.Grants.ToString()));

        return Envelope.New(Envelope.Kinds.Response, req.To, req.From, x.ToString());
    }

    private static Envelope HandlePair(Envelope req, RemoteGate gate, string storePath)
    {
        var keyId = req.KeyId ?? "";
        var pubKey = req.PubKey ?? "";

        // The public key handed over must really match the fingerprint it claims (KeyId is the first 16 characters of the public key's SHA-256)
        if (!string.IsNullOrEmpty(keyId) || !string.IsNullOrEmpty(pubKey))
        {
            if (string.IsNullOrEmpty(keyId) || string.IsNullOrEmpty(pubKey)
                || !string.Equals(SecureLink.LocalSigningKey.ComputeKeyId(pubKey), keyId, StringComparison.Ordinal))
            {
                gate.RecordCall("pair", false, "BAD_KEY", DateTimeOffset.Now);
                return Error(req, "BAD_KEY", FaceText.T("public key does not match the fingerprint (KeyId must be the first 16 characters of the public key's SHA-256)"));
            }
            // The pairing request itself is signed too: verify it with the public key it carries, against a key swapped in transit
            if (string.IsNullOrEmpty(req.Signature)
                || !EnvelopeSigning.Verify(req, pubKey).IsValid)
            {
                gate.RecordCall("pair", false, "BAD_SIGNATURE", DateTimeOffset.Now);
                return Error(req, "BAD_SIGNATURE", FaceText.T("the pairing request signature is not valid"));
            }
        }

        var r = gate.AcceptCode(req.From, req.Payload.Trim(), keyId, pubKey);
        gate.RecordCall("pair", r == PairingResult.Accepted, r.ToString(), DateTimeOffset.Now);
        SecureLink.EventStore.Append(EventPathOf(storePath),
            r == PairingResult.Accepted ? SecureLink.EventKinds.TrustPaired : SecureLink.EventKinds.TrustRejected,
            subject: "pair", peer: req.From, detail: r.ToString(), ok: r == PairingResult.Accepted);
        GateStore.Save(storePath, gate);
        return Envelope.New(Envelope.Kinds.Response, req.To, req.From, r.ToString());
    }

    private static async Task<Envelope> HandleRequestAsync(
        Envelope req, RemoteGate gate, IFaceClient face, string storePath, CancellationToken ct)
    {
        // (1) identity gate
        if (!gate.IsPaired(req.From))
        {
            gate.RecordCall("(request)", false, "NOT_PAIRED", DateTimeOffset.Now);
            SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolDenied,
                subject: "(request)", peer: req.From, detail: FaceText.T("unpaired node"), ok: false);
            return Error(req, "NOT_PAIRED", FaceText.F("unpaired node: {0}", req.From));
        }

        XElement call;
        try { call = XElement.Parse(req.Payload); }
        catch { return Error(req, "BAD_REQUEST", FaceText.T("Payload is not valid XML")); }

        if (call.Name.LocalName != "call")
            return Error(req, "BAD_REQUEST", FaceText.T("Payload must be a single call element"));

        var tool = (string?)call.Element("name") ?? "";
        if (string.IsNullOrEmpty(tool))
            return Error(req, "BAD_REQUEST", FaceText.T("call is missing name"));

        // (2) tool authorization gate: judged directly by the real tool name
        if (!gate.AllowsTool(req.From, tool))
        {
            gate.RecordCall(tool, false, "TOOL_NOT_GRANTED", DateTimeOffset.Now, req.From);
            SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolDenied,
                subject: tool, peer: req.From, detail: FaceText.T("not authorized for this node"), ok: false);
            return Error(req, "TOOL_NOT_GRANTED", FaceText.F("tool {0} is not authorized for this node", tool));
        }

        // (3) forward to the runtime verbatim: whether it is exposed and whether the scope allows it are both decided there
        var reply = await face.CallAsync($"RemoteToolFace/{req.From}", call, ct);
        gate.RecordCall(tool, reply.Ok, reply.ErrorCode, DateTimeOffset.Now, req.From);
        SecureLink.EventStore.Append(EventPathOf(storePath), SecureLink.EventKinds.ToolCalled,
            subject: tool, peer: req.From,
            detail: reply.Ok ? (reply.Output.Length > 120 ? reply.Output[..120] + "…" : reply.Output) : reply.ErrorMessage,
            ok: reply.Ok);
        return Reply(req, reply);
    }

    private static Envelope Reply(Envelope req, FaceReply reply)
    {
        var x = new XElement("FaceResponse",
            new XElement("Tool", reply.Tool),
            new XElement("Truncated", reply.Truncated));

        // 2026-12-06 · OC review P0-1: Output is carried whether it succeeded or failed.
        // Before, Output came only on success; on failure a remote AI read "see output for the reason" with no output --
        // that is how the 11 blind failures on 001/002 happened.
        x.Add(new XElement("Output", reply.Output ?? ""));
        if (!reply.Ok)
            x.Add(new XElement("Error",
                new XAttribute("code", reply.ErrorCode ?? "INTERNAL"),
                reply.ErrorMessage ?? ""));

        return Envelope.New(Envelope.Kinds.Response, req.To, req.From, x.ToString());
    }

    private static Envelope Error(Envelope req, string code, string msg)
        => Reply(req, new FaceReply(false, "", "", code, msg, false));
}
