# RemoteToolFace v1.0.2 (beta)

[中文](RELEASE-1.0.2.zh-CN.md) · [日本語](RELEASE-1.0.2.ja.md)

Released: 2026-12-04 · Previous: [v1.0.1](RELEASE-1.0.1.md)

RemoteToolFace v1.0.2 adds a desktop window and an event log. The gate model is unchanged.

## What's new

### A window of its own

RemoteToolFace now ships a desktop window (`rtfui`) next to the command line (`rtf`):

    rtf ui

It shows, live and in one place: whether the server is listening and where, the gate state,
the paired node, the current pairing code with its expiry, the granted tool names, and the
last call with its result.

### Every action leaves a trace

Pairing, opening and closing the gate, revoking, every tool call and every denial now append
one entry to `~/.remotetoolface/events.xml`.

    rtf events             # last 20 actions
    rtf events --count 50  # last 50

### State survives a reset

`rtf status` reports work status — last peer, last tool, success or failure, call count —
stored in `~/.remotetoolface/gate.xml`. This survives `wb reset`, a new session, or a terminal
restart. The pairing ends only when **the peer revokes** or **the owner explicitly says so**.

### A note on scope

This window shows only what the tool face owns: pairing, gate, grants, calls. File transfers
belong to SecureLink and are not repeated here.

## Important: the package is much larger

| | v1.0.1 | v1.0.2 |
|---|---|---|
| macOS package | tens of KB | about 11 MB |
| Windows package | tens of KB | about 9.3 MB |

The window uses Avalonia, a cross-platform UI framework that brings its own runtime
libraries. **The command line alone is still small and dependency-free** — if you only
need the CLI, the window executable is never started.

## Assets

| File | SHA-256 |
|---|---|
| `remotetoolface-1.0.2-macos-arm64.tar.gz` | `6b37341d63bce31b1987ddb036360626371c06664f6435174ddf2e285d2323d3` |
| `remotetoolface-1.0.2-winx64.tar.gz` | `e11982171076820d263c3534e1119be8d4e6143fa1514d527cc5e23ebe599ecf` |

Each archive also ships a matching `.sha256` file in the form `<hash>  <file>`.

## Running it

Requires the **.NET 10 Runtime** (not the SDK): <https://dotnet.microsoft.com/download>

    tar -xzf remotetoolface-1.0.2-macos-arm64.tar.gz -C ./remotetoolface
    cd remotetoolface
    ./rtf.sh status        # command line
    ./rtfui              # desktop window

On Windows, unpack the `winx64` archive and use `.cmd` launchers and `.exe` binaries.

## Known limitations

- The window polls its state files once per second; it does not push.
- The event log keeps the most recent 500 entries.
- Transfer and gate state live in the user home directory, not in the repository.

## Upgrade notes

Drop-in replacement. Existing state files are read as-is; new fields default to empty.
