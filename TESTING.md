# RemoteToolFace — How to test

[English](TESTING.md) · [中文](TESTING.zh-CN.md) · [日本語](TESTING.ja.md)

> Two layers: unit self-test (runs in memory) and an isolated live test (real TCP + real rtf + multiple instances).

## 1. Unit self-test (no network, touches no real state)

```bash
cd software-company/e_skill/RemoteToolFace
dotnet run --project SelfTest/SelfTest.csproj -c Release
```

Criterion: the last line reads --- PASS 70 · FAIL 0 ---

Coverage: pairing and the state machine, the two gates (identity / authorization), envelope round trip, instance identity (WB-AGENT name + pairing code), one to many (peer roster, per-peer grants, per-peer statistics), the runtime's failure receipt carried back verbatim, honest errors when the endpoint is unavailable, the new WB endpoint location (find `state/remote-tool/face-<name>.sock` by instance name, instance-name sanitizing, token path derivation), signed identity, session encryption.

## 2. Isolated live test: A controls B / C / D (five basic tools)

The unit self-test runs an in-memory fake client; the isolated test runs real TCP + the real rtf command line + a real socket endpoint.

Three isolation pieces (so the three machines never interfere):

| Item | Environment variable | Purpose |
|---|---|---|
| one endpoint directory per machine | RTF_FACE_DIR=some dir (or let the stand-in build `<config dir>/state/remote-tool/face-<name>.sock`) | each `face-<instance name>.sock` and `.token` stay apart (new WB layout; HOME no longer decides the endpoint location) |
| one state file per machine | RTF_GATE_FILE=some dir/gate.xml | its own pairing / gate / statistics |
| one port per machine | --port 19641/19642/19643 | each listens on its own |

Steps:

1. Start three runtime endpoints with "controlled mode on" — see section 3
2. Start the service on each: RTF_GATE_FILE=... RTF_FACE_DIR=... rtf.sh serve --no-ui --bind 127.0.0.1 --port 1964x
3. Pair and open the gate on each: rtf pair → rtf accept peer code → rtf open --tools read,list,write,edit,exec
4. Controller A calls the five basic tools on each machine:
   - rtf call 127.0.0.1:1964x read path file
   - rtf call 127.0.0.1:1964x list path directory
   - rtf call 127.0.0.1:1964x write path file content text
   - rtf call 127.0.0.1:1964x edit path file oldText old newText new
   - rtf call 127.0.0.1:1964x exec command "echo ok; uname -s" --shell raw

Criterion: three machines × five tools all succeed; written files land on disk and the edit takes effect; an unauthorized tool is refused (`TOOL_NOT_GRANTED`); a closed gate is refused (`GATE_CLOSED`); a wrong instance name is refused (`AGENT_MISMATCH`).

## 3. Stand-in runtime endpoint (why and what)

Why not use the real runtime directly: the only entry to controlled mode, remote_control_mode, stops the local model — a process running a session cannot test itself. So the isolated test uses a "stand-in endpoint of the same message shape" to represent a runtime with "controlled mode on"; the chain rtf client → dispatch → RemoteFaceClient → endpoint is all real.

Three things the stand-in must copy exactly:

1. Path: new WB layout = `<instance config directory>/state/remote-tool/face-<instance name>.sock` (Unix domain socket) and a `.token` of the same name (a random token; the file content is the token); present only while controlled mode is on. Old / fallback = `~/.agentruntime/remote-tool/face.sock`. Tests can point `RTF_FACE_DIR` at the endpoint directory.
2. Frame: 4-byte little-endian length + UTF-8 XML (one question one answer; one connection one request)
3. Messages:
   - request: request version="1" id source time token, containing a call (name + arguments)
   - reply: response version="1" id ok time, containing tool / source / arrivedAt / truncated / output; a failure also carries an error code

Token check: the request's token attribute must equal the content of face.token, otherwise reply BAD_TOKEN.

The stand-in only implements the five basic tools: read (read a file), list (list a directory), write (write a file), edit (replace text), exec (/bin/sh -c runs a command, output + exit=N).

## 5. Four-role isolated test: A controls C, B controls D (A/B on one machine, C/D on another)

Why test this separately: when two controllers sit on one machine the machine name is the same; without distinguishing them, the controlled side would treat A and B as one person — whoever paired once, the other can use too.

How to isolate:

- C, D (controlled): their own endpoint directory (each `face-<instance name>.sock` and `.token`), their own RTF_GATE_FILE, their own ports 19661 / 19662;
- A, B (controllers): their own RTF_GATE_FILE / RTF_PEERS_FILE, reporting `--as wb-a` / `--as wb-b` on each call.

Steps:

1. Start the stand-in endpoints for C and D (each with its own config directory: `<config dir>/state/remote-tool/face-<instance name>.sock`, new WB path) — see section 3; both stand-ins must use the same compiled dll (do not use `dotnet run` to build on the fly; two of them collide in the build cache)
2. Start the controlled side on each: rtf serve --no-ui --port 19661 --agent wb-c --code 333333 (D uses 19662 / wb-d / 444444)
3. Pair: rtf call 127.0.0.1:19661 pair code --as wb-a --agent wb-c --code 333333; B with D likewise, using --as wb-b
4. Open each gate separately: rtf open --tools read,list,write,edit,exec --peer wb-a (D uses --peer wb-b)
5. A calls C's five basic tools one by one (with --as wb-a --agent wb-c --code 333333); B calls D

Criterion (all passed in a real test on 2026-12-16):

- A→C five tools (read / list / write / edit / exec) each rc=0; B→D likewise all five rc=0
- B→C and A→D are both refused: NOT_PAIRED (exit code 11)
- wrong pairing code BAD_CODE (exit code 20) · wrong instance name AGENT_MISMATCH (exit code 19)
- a controller without --as (falls back to the machine name) → NOT_PAIRED, proving the names really separate
- C's roster holds only wb-a and D's only wb-b; each statistics records only its own 5 successes
- Cleanup: both ports released, stand-in processes stopped, temp directories moved to the trash

## 4. Common problems

| Symptom | Cause | Remedy |
|---|---|---|
| `FACE_UNAVAILABLE` | the endpoint `face-<name>.sock` / `.token` does not exist | first let WB enter controlled mode with an instance name: `remote_control_mode{state:on,instance:<name>}` (the new endpoint exists only in controlled mode); then `rtf attach <name> [instance config directory]` |
| `GATE_CLOSED` | controlled mode is not on on this machine | the real runtime needs remote_control_mode state=on; a stand-in endpoint counts as on |
| `TOOL_NOT_GRANTED` | this tool is not authorized for this peer | rtf open --tools ... [--peer peer] |
| `NOT_PAIRED` | this peer is not on the roster | rtf accept peer code |
| `AGENT_MISMATCH` / `BAD_CODE` | instance name or pairing code mismatch | check rtf serve --agent X --code N |
| `LOCAL_TURN_ACTIVE` | the local model is still finishing the current turn | wait for the turn to end, then call again |
