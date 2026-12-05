# RemoteToolFace

**Expose a machine's tool face to an authorized peer — with pairing, per-tool authorization, and execution left where it belongs.**

[中文](README.zh-CN.md) · [日本語](README.ja.md)

> **Built for WhiteBox.** This is a skill for WhiteBox, a specific agent runtime: it assumes WhiteBox's tool protocol and its remote-control model. Other agent frameworks may borrow the ideas, but the code will not run without adaptation.

> **Status: v1.1.1 (beta)** — the API and error codes may still change.

## What it is

It lets an AI on one machine operate another machine — read files, run commands, make network requests — while guaranteeing two things: **nobody can touch that machine without the person in front of it knowing**, and that fact is visible on its screen.

## Three gates, deliberately separate

| Gate | Who judges | What it answers |
|---|---|---|
| Identity | this component | is this the paired peer? |
| Tool authorization | this component | may this peer use this tool name? |
| Execution scope | the local runtime | may this path / command be touched? |

**Why execution scope is not judged here:** the executor is the only one that knows its own boundaries. Two places judging the same rule will eventually disagree, and at that moment the rule is effectively gone.

## What it does not do

- **It executes nothing itself** — it is a messenger, handing requests to the local runtime.
- **It does not schedule between multiple controlling peers** — that belongs to a layer above.

## Quick start

Requires **.NET 10 Runtime** (not the SDK) and a WhiteBox runtime with the remote tool face enabled.

```bash
# on the machine to be controlled
./rtf/rtf.sh pair --ttl 30              # prints a six-digit code
./rtf/rtf.sh open --tools read,list,exec
./rtf/rtf.sh serve --bind <your-lan-ip> --port 8787

# on the controlling machine
./rtf/rtf.sh call <peer-ip>:8787 pair <code>
./rtf/rtf.sh call <peer-ip>:8787 read path /etc/hosts
```

> **Use the launcher script** (`rtf.sh` / `rtf.cmd`), not the raw `rtf` binary. The raw binary looks for .NET only in the system default location; if .NET lives elsewhere (e.g. `~/.dotnet`), it wrongly reports "You must install .NET".

## Order matters

The controlled machine **reports its parameters (IP / port / code) first, and only opens remote-control mode last**.

Because opening that mode stops the local model and locks the input area — at which point it can no longer tell the other side anything. Reversing the order deadlocks. A person at that keyboard ends it with ⌘ESC (Ctrl+ESC on Windows).

## Known limits (honest list)

- **Requires a local WhiteBox runtime** — this is a messenger, not an executor.
- **No encryption on the transport** — pair, authorize, then decide how exposed you want to be.
- **The controlled machine's local model stops** while remote control is active; only a person at that keyboard can end it.
- **The pairing code expires** — 15 minutes by default, adjustable with `--ttl`. It is void the moment pairing succeeds, independent of how long the connection lasts.

## What's in the box

| Path | What |
|---|---|
| `src/` | Three gates, pairing, dispatch, runtime client, listener |
| `Cli/` | The `rtf` command |
| `SelfTest/` | 40 self-checks |
| `dist/osx-arm64/`, `dist/win-x64/` | Prebuilt binaries with launcher scripts |
| `SKILL.md` | Usage notes for an AI agent |
| `DESIGN.md` | Why it is built this way |

## Verify it yourself

```bash
dotnet build src/RemoteToolFace.csproj -c Debug
dotnet build Cli/Cli.csproj -c Debug
dotnet run --project SelfTest/SelfTest.csproj -c Debug   # expect PASS 40 · FAIL 0
```

## Downloads

Prebuilt binaries are attached to each release: see the **Assets** section of
<https://github.com/18040659483r0-pixel/RemoteToolFace/releases/latest>

## License

MIT — see [LICENSE](LICENSE).