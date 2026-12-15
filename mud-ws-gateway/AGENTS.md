# AGENTS.md - mud-ws-gateway (Python aiohttp WebSocket Gateway)

aiohttp-based WebSocket proxy between the browser client (`MudClient`) and the C++ server (`ModularMudServer`). Speaks JSON envelopes on the browser side and raw TCP telnet (IAC + GMCP) on the server side.

## Workspace Identity

- Package name: `mud-ws-gateway` (Python package `mud-gateway`).
- Workspace root: `mud-ws-gateway/`.
- Python tooling: `uv` (see `pyproject.toml`). **Python >= 3.12.**

## Common Commands

| Task | Command |
|------|---------|
| Install (uv) | `uv sync` |
| Dev server | `uv run mud-gateway` (or `python -m mud_gateway`) |
| Tests | `uv run pytest` (inside `mud-ws-gateway/`) |
| Lint | `uv run ruff check` |

(From repo root, the shortcut is `npm run dev:gateway`. There is no uvicorn and no `main.py` — the entry point is the `mud-gateway` console script -> `src/mud_gateway/__main__.py:main`.)

## Module Map

| File | Role |
|---|---|
| `src/mud_gateway/__main__.py` | Entry point: env config, JSON-structured stderr logging, `web.run_app` |
| `src/mud_gateway/app.py` | aiohttp app factory. Routes: `GET /health` (200 ok / 503 starting) and `GET /ws`. One TCP connection per WebSocket connection |
| `src/mud_gateway/bridge.py` | Bidirectional relay: two tasks (`_ws_to_tcp` / `_tcp_to_ws`), first to finish wins, closes WS 1011 on upstream fault; sends the GMCP greeting on TCP open |
| `src/mud_gateway/session.py` | `GMCPSession` — per-connection translator: server bytes -> envelopes (text line-buffered on `\n`; GMCP subneg -> module + JSON; GMCP negotiation -> one `negotiate` envelope), browser envelopes -> bytes. Invalid browser input raises `BrowserInputError` -> `error` envelope. Does **no** subscription filtering by design — that is the C++ server's job |
| `src/mud_gateway/telnet.py` | Pure-data telnet decoder (IAC state machine, subnegotiation) — a byte-compatible mirror of the C++ `TelnetCodec`. Constants: IAC/WILL/WONT/DO/DONT/SB/SE, **GMCP = 201**. `parse_gmcp_payload` expects `"module" <json>` with a mandatory space |
| `src/mud_gateway/gmcp.py` | Envelope builders + `parse_browser_envelope` + `SUPPORTED_MODULES` (22-module catalog, documentation-only) |
| `src/mud_gateway/config.py` | Frozen dataclass from env: `MUD_HOST` (127.0.0.1), `MUD_PORT` (27015), `WS_HOST` (0.0.0.0), `WS_PORT` (8443), `LOG_LEVEL` (info), `IDLE_TIMEOUT_S` (1800) |

## Envelope protocol (the core artifact)

WebSocket text frames, single-line JSON each:

- server -> browser: `{channel:'text',data}` | `{channel:'gmcp',module,data?,text?}` | `{channel:'negotiate',option,state}` | `{channel:'error',message}`
- browser -> server: `{channel:'text',data}` | `{channel:'gmcp',module,data}`
- Fallback escape hatches: non-JSON text that doesn't start with `{` is forwarded raw to TCP; binary frames pass through raw. Malformed JSON that starts with `{` is rejected with an `error` envelope.

The authoritative shapes live in the `gmcp.py` module docstring; the client-side mirror is `MudClient/composables/useMudSocket.ts` (`parseEnvelope`). Design doc: `docs/GMCP.md` at the repo root (partially stale — trust the code when in doubt).

## GMCP semantics

- The gateway sends `IAC WILL GMCP` + `IAC DO GMCP` immediately on TCP connect; the C++ server independently sends its own WILL/DO on accept — the double negotiation is expected, either side's flips `gmcp_ready`.
- Subscription filtering lives in the C++ server (`ClientConnection::subscribedModules`, empty set = subscribe-all). The gateway forwards everything.
- The module catalog is a 3-way sync: `gmcp.py SUPPORTED_MODULES` <-> `ModularMudServer/Include/Networking/GMCPModules.h` <-> the client's subscription list. Change one, change the others.

## Tests & Lint

- `pytest` with `pytest-asyncio` in auto mode, `testpaths = ["tests"]`, `pythonpath = ["src"]`, `-v --tb=short`.
- `tests/conftest.py` provides an in-memory TCP echo server fixture; `test_telnet.py` covers the pure codec; `test_bridge.py` runs end-to-end through the real relay with `aiohttp.test_utils.TestClient` (no bridge mocking).
- Ruff: line-length 100, target py312, isort rules enabled (`I`), `S101` ignored in tests. No mypy.

## Conventions

- Async everywhere — do not block the event loop.
- Keep `telnet.py` byte-compatible with the C++ `TelnetCodec` (see `ModularMudServer/Src/Networking/TelnetCodec.cpp`).
- Docker: `python:3.12-slim` + uv, entrypoint `/app/.venv/bin/mud-gateway`, HEALTHCHECK hits `/health`.

## Cross-Server Notes

- This package's envelope protocol is the **authoritative client-facing contract**. Changes cascade to `MudClient/composables/useMudSocket.ts` (the real counterpart — MudAdmin does not speak this protocol) and to the C++ telnet/GMCP layer.
- The C++ server connection is raw TCP — see how `ModularMudServer/Server.cpp` and `TelnetCodec` frame messages before changing anything here.
- See root `AGENTS.md` for project-wide rules.
