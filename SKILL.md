# RemoteToolFace — Open this machine's tool face to an authorized peer

[English](SKILL.md) · [中文](SKILL.zh-CN.md) · [日本語](SKILL.ja.md)

## ⚠️ Step 0 · Open the window first (hard gate; do not continue without it)

**Before `rtf serve` you must open the window with `rtf ui` first. While the window is not running, `rtf serve` refuses to start the service, returns exit code 3 and prints a message.**

- Open the window: `rtf ui` (there should be `rtfui` or `rtfui.exe` in the same directory)
- With no graphical environment at all: `rtf serve --no-ui` skips explicitly; a bypass is recorded in the event log (`ui-gate-bypassed`) and can be checked later
- Why this gate: the window is a separate process — nothing on the command line pulls it up, so without it, it never appears. On 2026-12-04 on controlled machine 002 the desktop was blank because the window had never been started. With the window up, the owner can **see** what you do on this machine; not seeing = not knowing = taking.
- Order: `rtf ui` → see the window → `rtf serve`. **Treat this as an iron rule; do not go further until it is done.**
- **Since 2026-12-16: the window carries its own service** — opening the window (`rtfui` / `rtfui.exe`, or `rtf ui`) starts the service in the background (port from environment variable `RTF_PORT`, default 8787; `RTF_BIND` likewise), and closing the window stops it. **The default entry is the window program itself**; no need to open a terminal and run `rtf serve`. `rtf serve` still exists (`--no-ui` old usage unchanged).

## When to use it

- When an AI on another machine should operate this machine (read files, run commands, make network requests);
- But it **must** be guaranteed that nobody can act on this machine without the owner knowing;
- "Who is touching my computer" must be visible in the interface.

## What it does not do

- **It executes nothing itself** — it is only a messenger; requests go to the local runtime, which executes them;
- **It does not judge "may this path be touched"** — that is the runtime's job; only the executor knows its own bounds;
- **It does not queue or schedule several controllers** — that is a layer further out.

## Two local gates

1. **Identity**: only the paired node may send requests; another machine pretending is refused;
2. **Tool authorization**: which tool names this peer may use (e.g. `read`, `exec`).

A third gate, "execution scope" (which paths, which commands), is judged by the runtime.

## Two roles

**Controlled side** (this machine is to be operated):

```
rtf pair                                   generate a six-digit code (valid 15 minutes by default)
rtf accept <peer id> <code>               for when the other side pairs back
rtf open --tools read,list,exec            open the gate, authorizing only these tools
rtf serve --bind <LAN IP> --port 8787    start the service
rtf close                                  close the gate
rtf revoke                                 revoke pairing
```

**Controller** (going to operate someone else):

```
rtf call <peer ip:port> pair <code>
rtf call <peer ip:port> read path /etc/hosts
rtf call <peer ip:port> exec command "uname -s"
rtf call <peer ip:port> web_fetch url https://example.com
```

## Multi-instance identity: WB-AGENT name + pairing code (added 2026-12-15)

Several WB instances may run on one host. `IP:port` is not enough — add two more things:

- **Instance name** (`--agent`) and **pairing code** (`--code`): set on the controlled side when `rtf serve` runs; carried in the envelope by the controller;
- A mismatch is refused: `AGENT_MISMATCH` (exit code 19) · `BAD_CODE` (exit code 20).

**Controlled side**:

```
rtf serve --bind <IP> --port 8787 --agent wb-mac-1 --code 123456
```

Without `--code` six digits are generated and printed at start. Once `--agent` is set, every non-probe request must carry the right name and pairing code (a probe ping is unrestricted — it has no side effects).

**Controller**:

```
rtf call <peer ip:port> read path /etc/hosts --agent wb-mac-1 --code 123456
rtf batch <peer ip:port> --file calls.xml --agent wb-mac-1 --code 123456
```

No `--agent` = old behaviour (no check).

## Controller self-reported name: `--as` (added 2026-12-16 · v1.5.0)

**When two controllers run on one computer (A and B in the same room), the machine name is the same — the controlled side would treat them as one peer**: whoever paired once, the other can use too — authorization is shared by accident.

`--as name` lets a controller report its own name, and the controlled side recognises it by that name:

    rtf call 127.0.0.1:19661 pair 550023 --as wb-a --agent wb-c --code 333333
    rtf call 127.0.0.1:19661 read path /etc/hosts --as wb-a --agent wb-c --code 333333
    rtf batch 127.0.0.1:19661 --file calls.xml --as wb-a --agent wb-c --code 333333

- Pair with `--as wb-a` and the controlled side records it as wb-a; afterwards only requests under that name are allowed;
- Another controller wb-b on the same machine connects ⇒ `NOT_PAIRED` (unpaired node), even with the instance name and pairing code;
- No `--as` = old behaviour (the machine name is used).

The four-role isolated test (A controls C, B controls D; A/B on one machine, C/D on another) is in TESTING.md section 5.

## One to many: one WB paired with several controllers at once (added 2026-12-16 · v1.3.0)

Before, the gate kept **one** paired peer and **one** authorization table — a second controller pairing would push the first out. Now it is a peer roster: each peer has its own authorization and its own switch.

- `rtf accept <peer id> <code>` — repeatable, adding peers one by one to the roster;
- `rtf open --tools read,exec [--peer peer]` — without `--peer` opens the gate for all paired peers (same grant); with `--peer` only for that one, and the grant goes to it alone;
- `rtf close [--peer peer]` / `rtf revoke [--peer peer]` — likewise; omit to apply to all;
- An incoming request is judged by **that peer's own** grant table (B having read does not mean C has it);
- `rtf status` "paired peers" lists all peers and the count, and **each peer's own statistics** (success count · last tool · whether it worked); the window shows the same line by line;
- In the window (`rtf ui`) "paired peers" shows each: `peer name · gate open/closed · its own grants`; plus a "peers I connected to" column (the controller view lists several).

## Tool names are WB's real names, not categories

**The ten callable from a peer**:

`read` `list` `write` `edit` `exec` `web_fetch` `web_search` `http_request` `web_download` `web_search_extract`

**The three not callable from a peer** (refused):

`index` `scope` `remote_control_mode`

**Why `remote_control_mode` is not given outward**: it is the switch itself. Giving it hands the key of the lock to someone outside the door.

## Controlled mode (where mistakes happen most)

The controlled side's runtime endpoint **works only while controlled mode is on**; otherwise it always answers `GATE_CLOSED`.

Once controlled mode is on: **the local model stops, input is locked**, and only the human can leave by pressing ⌘ESC (or Esc twice).

So the cross-machine order must be:

1. The controlled side first announces IP, port and code;
2. The controller pairs;
3. The controlled side opens the gate (`open`);
4. **Only then** enter controlled mode.

**The reverse deadlocks**: once it enters the mode it can no longer tell us the parameters.

## Three handy command-line switches (added 2026-12-06 · v1.0.4)

- `rtf call <peer> <tool> ... --summary` — one line of conclusion only (ok/code/rc/chars), good for scripts;
- `rtf call <peer> <tool> ... --xml` — the raw receipt only, for machine parsing;
- `rtf call <peer> <tool> ... --max-chars N` — the CLI truncates output itself (default 4000); **callers should not pipe into `| head`**.

## Output on failure too (2026-12-06 · v1.0.4)

When a remote tool fails, the receipt **always carries `<Output>`** (stdout/stderr/exit inside), no longer just "see output for the reason". This was the number-one issue named in the OC review: across the real calls on 001 and 002, all 11 failures were blind.

## Exit codes (2026-12-06 · v1.0.4)

`rtf call` returns a real exit code by error class, never guessed from text:

| Code | Meaning |
|---|---|
| 0 | success |
| 10 | controlled mode is off (GATE_CLOSED) |
| 11 | not paired (NOT_PAIRED) |
| 12 | tool not authorized (TOOL_NOT_GRANTED) |
| 13 | invalid arguments (INVALID_ARGS) |
| 14 | the tool ran but failed (TOOL_FAILED) |
| 15 | outside the allowed scope (SCOPE_DENIED) |
| 17 | refused by a local rule (POLICY_DENIED) |
| 19 | instance name mismatch (AGENT_MISMATCH) |
| 20 | pairing code mismatch (BAD_CODE) |
| 1 | other failure |

**Do not** pipe `rtf call` into `| head` — the exit code becomes the head command's 0 and a remote failure shows as success.

## Write a local file to the remote side (2026-12-06 · v1.0.4)

```
rtf put <host:port> <local file> <remote path>
```

The content is read verbatim from the local file and escaped by the program — no more `exec` with a PowerShell heredoc, and `E:\...` no longer becomes a weird local file. Acceptance: the remote file matches the local one byte for byte.

## Shell by platform · version handshake · call log (2026-12-06 · v1.1.0)

**The command is wrapped according to the peer platform (`--shell`)**:

```
rtf call <peer> exec --shell auto|powershell|cmd|sh|raw --command-file cmd.txt
```

- `auto` (default) picks from the platform recorded in the registry: Windows → `powershell -NoProfile -EncodedCommand <base64>`, Mac/Linux → `sh -c '...'`;
- PowerShell goes through a base64-encoded command, so `$ | " < >` is never eaten by the remote shell — the answer to the 44 `cmd /c` rounds on instance 002;
- When the peer platform is unknown it says so: "run `rtf peers --probe` once first".

**Version handshake**: `rtf peers --probe` records the peer's platform and version in the registry; `rtf peers` shows "platform / version" — before calling you can see "the other side is still old".

**Call log**: `rtf calls [--count N]` shows the latest N entries (default 10): time / peer / tool / duration / result. Kept at `~/.remotetoolface/calls.xml`, rolling at 200 entries. Split with `peers.xml`: peers is "how each peer last was", calls is "how every call was".

## Send several calls at once (2026-12-06 · v1.0.4)

```
rtf batch <host:port> --file <calls.xml> [--summary]
```

- File shape: a `<calls>` element holding several `<call><name>tool</name>…</call>`;
- The runtime still runs them **one by one** (receive one, run one); one failure does not affect later ones;
- `--summary` prints one line per call; without it the full `BatchResults` is printed;
- Overall exit code: 0 when all succeed, 1 when any fails;
- Use: 64 calls in one session on 002 can be pressed into a dozen local execs, saving half the turns.

## Command body via file, never through two layers of quotes (2026-12-06 · v1.0.4)

Commands containing `$`, `|`, `"`, `<`, `>` or CJK paths should not be assembled on the command line:

- `rtf call <peer> exec --command-file /path/to/cmd.txt` — the command body is read verbatim from a file;
- `rtf call <peer> --request /path/to/call.xml` — the whole `<call>` element is read from a file, zero escaping.

Both bypass the local and the remote shell; tested: CJK paths and pipes arrive byte for byte.

## Peer registry and two-section status (2026-12-06 · v1.0.4)

- `rtf peers` — list the peers I connected to: paired when, what the peer authorized, whether it worked last;
- `rtf peers --probe` — ask each "are you still there?": a **side-effect-free** probe asking only platform/version/status.
  **Runs no tool, changes no gate, does not re-pair**; an unpaired peer does not get the authorization list (that is its privacy).
- `rtf status` — two sections: `[server]` who connected to me / `[client]` whom I connected to;
- The registry is kept at `~/.remotetoolface/peers.xml` (same directory as `gate.xml`); `wb reset` does not touch it;
- **The registry only records whom I connected to and whether it worked; it holds no token** — having it cannot connect to a peer; the peer's pairing and authorization gates still apply;
- **Even a failed connection is recorded** (`lastError=UNREACHABLE`) — "why did it fail last time" is exactly what this table answers.

## Working condition and resuming across sessions (added 2026-12-04)

`rtf status` now reports **two groups**; do not look only at the first:

| Group | Answers | Fields |
|---|---|---|
| Gate state | **can it be used** | state / paired peers / authorized tools |
| Working condition | **how far it got last time** | last peer / last transfer / last tool / last result / success count |

**Why a second group**: the gate state only says open or not, never "with whom, what was called, whether it worked". A new session seeing only `Unpaired` cannot tell "never paired" from "paired then revoked" — and has to ask the owner again. With the second group you see at a glance whether and where to resume.

**Where the state is**: `~/.remotetoolface/gate.xml` (environment variable `RTF_GATE_FILE` overrides it). **In the home directory, not in the workspace.**

**Disconnect rule (set by the owner 2026-12-04)**:

- ✅ `wb reset` **does not clear** connection state — it clears the event stream and never reaches the state file under home;
- ✅ Change session, reopen the terminal, reboot — the state is still there;
- ❌ Only two cases justify disconnecting: **the peer revokes**, or **the owner explicitly tells you to disconnect**;
- ❌ Do not `rtf revoke` just because "there is a new session" or "it feels like starting over".

**Resume in three steps**:

```
rtf status                                  # (1) working condition: last peer, how far it got
rtf status                                  # (2) gate: only PairedOpen can work right away
rtf open --tools read,list,exec             # (3) if PairedButClosed, just open the gate again (no re-pairing)
```

Note: `PairedButClosed` needs no re-pairing — the pairing is intact, the gate is just closed. Only `Revoked` / `Unpaired` require pairing again.

## Common error codes

Two groups: **ours** (pairing and authorization layer) and **the runtime's** (execution layer). Tell them apart to know whom to ask.

### Produced by us (RemoteToolFace)

| Code | Meaning | What to do |
|---|---|---|
| `NOT_PAIRED` | not paired or revoked | `rtf pair` / `rtf accept` first |
| `TOOL_NOT_GRANTED` | this tool is not authorized for this peer | add it with `rtf open --tools ...` |

### Produced by the runtime (eleven, a closed set)

| Code | Meaning | What to do |
|---|---|---|
| `GATE_CLOSED` | controlled mode is off (the default) | have the other side enter controlled mode |
| `LOCAL_TURN_ACTIVE` | controlled mode is on, but the local side is still finishing a turn | retry the **same** call later; do not send in parallel |
| `BAD_REQUEST` | frame / XML / required field not in shape | check your own envelope |
| `BAD_TOKEN` | the local token does not match | re-read `face.token` |
| `UNKNOWN_TOOL` | tool name not registered | check the spelling |
| `TOOL_NOT_EXPOSED` | registered but not exposed (`index` / `scope` / `remote_control_mode`) | use one of the ten exposed |
| `INVALID_ARGS` | argument check failed (**including missing `path` / missing `command`**) | fix the arguments per the message |
| `POLICY_DENIED` | refused by a runtime rule (protected target / privilege / credential) | do not retry the same target |
| `SCOPE_DENIED` | outside the configured scope (path not under the root / program not authorized) | use an allowed path, or ask the peer to change config |
| `TOOL_FAILED` | the tool ran but failed (non-zero exit / target missing) | **this is a result, not a refusal**; carried back as is |
| `INTERNAL` | runtime internal exception | report the message back to the peer |

**Do not confuse `INVALID_ARGS` with `SCOPE_DENIED`** (a patch after the freeze fixed this):

- **Missing argument** (`read` with `symbol` but no `path`) → `INVALID_ARGS`, your own mistake;
- **Really out of bounds** (path not under the allowed root, program not authorized) → `SCOPE_DENIED`, blocked by configuration.

Before, a missing argument leaked to the tool layer and reported `TOOL_FAILED`, easily misread as "blocked by scope" and chased in the wrong direction.

**Basis**: runtime freeze, see `whitebox/docs/FREEZE-1.2.2.md` section 6 (post-freeze patch; protocol unchanged, error-code set unchanged, tests 1428/1428).

## Pitfalls

- **State records overwritten concurrently**: when sender and receiver write the state file at once, a fixed `.tmp` temp name collides (seen in testing: a success written as a failure). Now "path + process id + random string".
- **The pairing code expires**: 15 minutes by default, adjustable with `--ttl` (1 to 60 minutes). An asynchronous channel needs enough round-trip time;
- **The code goes through the bulletin board, not a person**: relaying by word of mouth is slow; writing it into a file for the other side is more reliable;
- **The firewall must allow it**: tick "Private network" when the controlled side starts the service, otherwise nothing connects;
- **Announce parameters before entering the mode**: wrong order deadlocks;
- **The main switch is off by default**: without `rtf open`, every request is refused.

## Version

**v1.7.0 (beta)** — not final; API and error codes may change.

v1.7.0 change (2026-12-17): encrypted session channel — handshake ENC1HELLO/ENC1WELCOME (ephemeral ECDH P-256 + long-term key signature against man-in-the-middle), then every frame AES-256-GCM + monotonic sequence number against replay; the server remains compatible with old plaintext. Self-test 70 checks.

v1.6.0 change (2026-12-17): signed identity — identity is decided by a long-term key (signing.key); the public key is handed over at pairing; every request is signed + time window + replay protection; machine name / IP are labels only. Uses the CryptoAuth.RsaSha256 component (shipped in this repo as SecureLink/CryptoAuth.RsaSha256).

- v1.5.1 change (2026-12-16): follows the new WB (1.3.3.00+) endpoint layout — on entering controlled mode the endpoint is built by instance name at `<instance config directory>/state/remote-tool/face-<instance name>.sock`, removed on exit; `rtf attach <instance name> [instance config directory]` finds it by the new path (old `~/.agentruntime/remote-tool` as fallback); the default client no longer hard-codes HOME. Self-test 64 checks.

Version number single source: `<Version>` in `Cli/Cli.csproj`; query current version: `rtf.sh --version`.

## Build artifacts (use without building)

`dist/` holds artifacts for two platforms:

```
dist/osx-arm64/     rtf.sh    rtf.dll    RemoteToolFace.dll    SecureLink.dll    *.json
dist/win-x64/       rtf.cmd   rtf.dll    rtf.exe    RemoteToolFace.dll    SecureLink.dll    *.json
```

**Use the start script; do not run `rtf` / `rtf.exe` directly.**

```bash
./dist/osx-arm64/rtf.sh status
dist\win-x64\rtf.cmd pair --ttl 30
```

**Why the script is required**: the launcher looks for .NET in the default system location. If .NET is installed elsewhere (for example by the official script into `~/.dotnet`), running directly falsely reports "You must install .NET". The script first locates `dotnet`, then hands the dll to it.

**Runtime requirement**: the **.NET 10 runtime** (not the SDK). Download: https://dotnet.microsoft.com/download

**Note `RemoteToolFace.dll` depends on `SecureLink.dll`**; both files must be present, never copy just one.

## Where the code is

`software-company/e_skill/RemoteToolFace/`

- `src/RemoteGate.cs` the three gates
- `src/PairingSession.cs` pairing
- `src/Dispatch.cs` dispatch (forwards to the runtime after the gates)
- `src/RemoteFaceClient.cs` talks to the local runtime endpoint
- `src/ServerLoop.cs` cross-machine listener
- `Cli/` command line (`rtf`)
- `SelfTest/` self-test (70 checks)
- `NEXT-STEPS-HANDOFF.md` handover and next steps

## Multi-instance on one machine: give the instance name when entering controlled mode (changed 2026-12-16)

**Rule: when several WB instances run on one computer (each entering controlled mode), give the instance name at the moment controlled mode is entered —
`remote_control_mode{state:on,instance:<name>}`; the endpoint file is created on the spot as `face-<name>.sock`.
Without an instance name the tool errors and does not enter controlled mode; leaving controlled mode stops the endpoint on the spot.**

**WB side (v1.3.3.00 / since 2026-12-16, changed)**:
- On start it **no longer pre-creates** any `face.sock`, and is **no longer fixed in HOME**;
- It is created the moment controlled mode is entered, under **the instance's own state directory**:
  `<instance config directory>/state/remote-tool/face-<instance name>.sock` (with `.token` / `.xml` / `.audit.log` of the same name)
  — the instance config directory is where that instance's `config.xml` lives;
- Entry given: `remote_control_mode{state:on,instance:<instance name>}`; **without instance ⇒ the tool errors and does not enter controlled mode**;
- Leaving controlled mode (the human presses ⌘ESC / Ctrl+ESC or Esc twice) ⇒ the endpoint stops on the spot and its file is removed;
- Startup argument `--instance` / environment variable `WB_INSTANCE` are withdrawn (an intermediate version; do not use);
- Characters such as separators in an instance name become `_`; a name made only of dots (`.` / `..`) is replaced too.

Why "one HOME per instance" is no longer used (morning of 2026-12-16, overturned the same day):
on Windows .NET ignores changed `HOME` / `USERPROFILE`, so two instances still share one endpoint and the later one pushes the earlier out.

**Standard procedure**
1. Let WB enter controlled mode with the instance name: `remote_control_mode{state:on,instance:wb-001}`
   (only then the endpoint appears; before entering controlled mode the file does not exist)
2. Register the endpoint in the roster — the name alone is enough; the skill finds it by the new rule
   `<instance config directory>/state/remote-tool/face-wb-001.sock`:
   `rtf attach wb-001`
   when the current directory is not that instance's config directory, pass the config directory (where `config.xml` lives) as the second argument:
   `rtf attach wb-001 <instance config directory>`
   (or give the endpoint file path directly: `rtf attach wb-001 <...>/state/remote-tool/face-wb-001.sock`)
3. Name the target when calling: `rtf call <peer ip:port> read path /etc/hosts --instance wb-001`
4. Look at the roster: `rtf instances` — each name should point to a **different** socket path.
5. After leaving controlled mode the endpoint file disappears; the roster entry stays and recovers on re-entering.

## Signed identity (v1.6.0 · 2026-12-17 · pair once, recognized after network or name changes)

- **Why**: the old way only knew "instance name + 6-digit pairing code"; changing network / renaming the machine (Mac becomes `…-2` on a hotspot) returned `NOT_PAIRED`. Now identity is decided by a **long-term key**; machine name and IP are labels only.
- **Where the key is**: `signing.key` in the state file's directory (`RTF_SIGNING_KEY` / `SLT_SIGNING_KEY` override it); mode 600 on Unix. **The private key never leaves the machine.** Identity id = first 16 characters of the SHA-256 of the public key PEM (`keyid`).
- **Pairing**: the `pair` request carries the public key + signature automatically (no extra command); the server checks `keyid == SHA-256(pubkey)[..16]` and verifies the signature, then remembers the key for that peer. **Pairing is needed once.**
- **Every later request**: signed automatically (`KeyId / Timestamp / Nonce / Signature` → canonical text in `EnvelopeSigning.Canonical`). The server finds the peer by `keyid` → verifies → ±120s window → replay protection.
- **New errors**: `BAD_SIGNATURE` (changed / wrong signature) · `STALE` (expired) · `REPLAY` · `BAD_KEY` (public key does not match the fingerprint). `NOT_PAIRED` now means "this key was never paired".
- **Unsigned old requests still match by name** (backward compatible) — removable once all four ends upgrade.
- **After upgrading**: all four ends move to v1.6.0; **old pairing records have no key → pair once again** (`rtf pair` → peer `rtf call … pair <code>`), then it lasts.
- **Not done yet**: the channel is still plaintext (signing only proves who sent it and that it was not changed; it does not hide it). Encryption is step two.

## Session encryption (v1.7.0 · 2026-12-17)

- The channel is now **encrypted**: the handshake is signed by the long-term key (against man-in-the-middle), the session key comes from ephemeral ECDH (P-256) on both sides, and every frame afterwards is AES-256-GCM with a monotonic sequence number (replay refused).
- **No new command needed** — use `rtf call …` / `slt send …` as before; the handshake completes automatically.
- The server stays compatible with old versions: a plaintext first frame (old client) is still accepted; once all four ends are 1.7.0 the whole link is encrypted.
- New errors: `E2E_PROTOCOL` (peer does not support encryption) · `E2E_BAD_SIGNATURE` · `E2E_KEY_MISMATCH` · `E2E_REPLAY`.
- Upgrade note: all four ends need the 1.7.0 package (a 1.6.0 client can talk to a 1.7.0 server, just not encrypted); **upgrade first, then re-pair** (or keep the 1.6.0 key record; the encrypted handshake uses the same long-term key).
