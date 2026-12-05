# RemoteToolFace v1.1.1 (beta)

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.1.1/beta/RELEASE-1.1.1.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.1.1/beta/RELEASE-1.1.1.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.1.1/beta/RELEASE-1.1.1.ja.md)

Released: 2026-12-06 · Previous: [v1.0.2](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.1.1/beta/RELEASE-1.0.2.md)

This release makes remote calls diagnosable, keeps trust state across sessions, and makes the desktop window mandatory before serving.

## What changed

- **Failed calls now return output.** A failed remote call carries both the error code and the tool's stdout/stderr. Previously the reply said "see output" while attaching nothing, leaving every failure undiagnosable without another round trip.
- **Classified exit codes.** rtf call exits with 10 (gate closed), 11 (not paired), 12 (tool not granted), 13 (invalid args), 14 (tool failed), 15 (scope denied) or 17 (policy denied). Scripts no longer parse text to learn whether a call worked.
- **Verbatim parameters.** --command-file reads a command from a file and --request reads a whole call element. Dollar signs, pipes, quotes, angle brackets and non-ASCII paths cross both shells unchanged.
- **Peer registry.** rtf peers lists the peers this machine has called: when pairing happened, which tools they granted, and whether the last call worked. --probe asks a peer for its platform and version without running any tool and without touching the gate.
- **Two-pane status.** rtf status separates server (who may connect here) from client (whom this machine has called), so a fresh session can tell "never paired" apart from "paired, then revoked".
- **Platform-aware shell.** --shell auto wraps an exec command for the peer's platform: PowerShell EncodedCommand on Windows, sh -c elsewhere.
- **Call log.** rtf calls prints recent calls (peer, tool, duration, outcome), kept in the user home directory under .remotetoolface/calls.xml.
- **Batch calls.** rtf batch sends several calls from one local invocation and reports each result separately; one failure does not stop the rest.
- **Remote write.** rtf put copies a local file to the peer without hand-rolled escaping.
- **Window gate.** rtf serve refuses to start unless the desktop window is running (exit code 3); --no-ui skips it explicitly and the skip is recorded in the event log.

## Assets

| File | SHA-256 |
|---|---|
| remotetoolface-1.1.1-macos-arm64.tar.gz | 731fd3146c07a0be18471937ce3cd9a662ba458935886bc910c86a108f0d3117 |
| remotetoolface-1.1.1-winx64.tar.gz | aea0fa303c5b490a90504d131d0c431778bd98777580bbb45770ef44ee8cc8e6 |

Both archives are framework-dependent (the .NET 10 runtime must be installed). Unpack a directory, run rtf ui to open the status window, then rtf serve to accept calls.
