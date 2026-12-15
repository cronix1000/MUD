# AGENTS.md - MudClient (Nuxt 3 Player Client)

Browser-based player client using Nuxt 3 + xterm.js. Connects to the C++ server through `mud-ws-gateway`.

## Workspace Identity

- Package name: `mudclient` (lowercase — referenced as such in root scripts).
- Workspace root: `MudClient/`.
- Classic Nuxt 3 root layout: `components/`, `composables/`, `pages/`, `assets/` at the package root — **no `app/` dir** (contrast with MudAdmin's Nuxt 4 layout).

## Common Commands

| Task | Command |
|------|---------|
| Dev server | `npm --workspace mudclient run dev` |
| Build | `npm --workspace mudclient run build` |
| Typecheck | `npm --workspace mudclient run typecheck` |
| Generate static | `npm --workspace mudclient run generate` |

(From repo root, the shortcut is `npm run dev:client` / `npm run build:client` / `npm run typecheck:client`. `npm run dev:clientGateway` runs client + gateway together.)

## Architecture

Deliberately minimal SPA — the terminal is the game UI:

- `nuxt.config.ts` sets `ssr: false` (pure SPA) and `components.dirs` with `pathPrefix: false`.
- `pages/index.vue` is the single page: the terminal plus connection status badges.
- `components/MudTerminal.vue` — the xterm.js terminal (`@xterm/xterm` with FitAddon + WebLinksAddon, `convertEol: true`, 5000 scrollback). Handles local line editing (buffers keystrokes, sends on Enter, `\u007f` backspace) and the `renderIncoming()` line-rewrite trick (`\r\x1b[0K` + re-echo of pending input) so incoming text doesn't corrupt the pending input line. ANSI bytes pass through inside `text.data` and are rendered by xterm itself — do not parse ANSI in JS.
- `components/widgets/ZoneBadge.vue` — GMCP `Room.Info`-driven zone chip; the only GMCP-driven UI outside the terminal today.
- No panels/draggable-widget framework — a previous experiment (`Grid.vue`, `widgets/Character.vue`, `useCharPanel.ts`, `vue3-moveable`) was removed. `Room.Map`, `Char.Vitals`, and `Inventory.*` are subscribed to but currently have no consumer UI.

## WebSocket protocol

- `composables/useMudSocket.ts` owns the connection — anything that talks to the gateway goes here, never in components. Singleton per URL with exponential-backoff reconnect (1s x2^attempt, cap 30s, reset on open).
- Envelope protocol (single-line JSON per WebSocket text frame), validated in `parseEnvelope`:
  - server -> browser: `{channel:'text',data}` | `{channel:'gmcp',module,data?,text?}` | `{channel:'negotiate',option,state}` | `{channel:'error',message}`
  - browser -> server: `{channel:'text',data}` | `{channel:'gmcp',module,data}`
- On open the client sends `Client.Subscriptions.List` with `Char.Vitals`, `Char.Name`, `Room.Info`, `Room.Map`, `Inventory.Items`, `Comm.Channel.Text`, `Entity.Inspect`.
- The contract is defined in `docs/GMCP.md` (repo root) and `mud-ws-gateway/src/mud_gateway/gmcp.py`; `useMudSocket.ts` is the client-side mirror. Keep all three in sync (see root `AGENTS.md` cross-server rule).
- GMCP consumption pattern: `composables/useGMCPStore.ts` exposes `update(module, data)` / `subscribe(module, cb)` / `latest(module)`; components react to module data through it rather than touching the socket directly.

## Configuration

Gateway URL comes from `runtimeConfig.public.mudWsUrl` (default `ws://localhost:8443/ws`), overridable in deployments via `NUXT_PUBLIC_MUD_WS_URL`.

## Conventions

- Vue 3 `<script setup>` SFCs; strict TypeScript (`strict`, `noUncheckedIndexedAccess`, `noImplicitOverride` in `tsconfig.json`).
- Tailwind (v3) for styling. shadcn-vue primitives (`components/ui/`, `shadcn-nuxt` + `radix-vue`, `cn()` helper in `lib/utils.ts`).
- No client test infrastructure exists today.

## Cross-Server Notes

- The WebSocket message protocol lives in `composables/` and **must** match the gateway in `mud-ws-gateway/src/` and the server in `ModularMudServer/NetworkSystem.*` / `TelnetCodec.*`.
- See root `AGENTS.md` for project-wide rules.
