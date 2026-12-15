# Refactor AI files (AGENTS.md x5) to reflect the current engine state

## Context

Three Explore agents audited every package against its `AGENTS.md`. The docs have drifted badly from the code (much of it Postgres-cutover and world.entities-era drift, plus uncommitted working-tree changes that ARE the current state). Wrong docs actively mislead future agent sessions, since these files override default behavior. Additionally, a few `package.json` scripts dangle against deleted files and would break the first agent that runs them.

**Decisions applied (recommended options, user did not answer):** capture the user's roadmap in a short "planned systems" section; rewrite as current-state reference (drop Layer 1/2/3 audit history); fix the dangling package.json entries alongside the AGENTS.md files.

## Verified current-state facts driving the rewrite

- **C++ server**: `SQLiteDatabase` is deleted — Postgres only (`MUD_DATABASE_URL` fatal at boot). C++23 (not 17). vcpkg manifest = libpqxx, sol2, nlohmann-json, lua (no sqlite3). Tests are `test_pg_loaders`, `test_telnet_codec`, `test_entity_resolver`, `test_skill_verbs` (no `test_db_loaders`). `get_meta` IS wired (old "meta problem" section is wrong). Crafting moved to `CraftSystem::ProcessCraft`. Scripts load via `master_file.lua` chain, not a glob. New undocumented subsystems: magic/casting (`cast` → `ScriptManager::ExecuteCast` → Lua `Circle.state`), resource gathering nodes, `AdminConsole` (TCP 27016, `MUD_ADMIN_TOKEN`), GMCP module catalog, `MUD_SCRIPTS_PATH`. EventBus bridges now also include `SkillLevelUp`, `EntityDeath`, `FactionChange`.
- **MudAdmin**: no `/admin` URL prefix anymore; live pages are `/overview`, `/world/regions` (+map), `/scripts`, `/snapshots`, `/console` (new TCP console bridge), `/_migrate`, `/[table]`, `/entities/{type}` — everything else is a redirect stub. Seed endpoints deleted. Migrations back up via `pg_dump` (optional, default on), not `mud.db.bak`. Rooms save one `PUT` doc. New: `glyph` widget + `GlyphField.vue`, `componentRegistry.ts` + `AdminComponentEditor`, truecolor ANSI, `resource` entity type (19 schema types), `ALLOWED_TABLES` reduced to 3 player tables, `column-refs.ts` deleted in favor of Postgres FK introspection.
- **MudClient**: minimal SPA (`ssr: false`) — `MudTerminal.vue` + `ZoneBadge` + `useMudSocket`/`useGMCPStore` only; the draggable-panel experiment (`Grid.vue`, `widgets/Character.vue`, `useCharPanel.ts`, `vue3-moveable`) was just deleted. Envelope protocol: `text | gmcp | negotiate | error`.
- **Gateway**: aiohttp (NOT FastAPI/websockets), Python >=3.12 (not 3.11), run via `uv run mud-gateway` (no uvicorn/`main.py` exists). Envelope JSON protocol + telnet codec mirroring C++ `TelnetCodec`; 22-module GMCP catalog synced 3-way; subscription filtering lives server-side.
- **Root**: rule 2 claims "The repo isn't a git repo" — false. `typecheck:admin` and `db:import` point at nonexistent scripts; gateway `start` references deleted uvicorn entry.

## File changes

### 1. `ModularMudServer/AGENTS.md` — full rewrite (heaviest)

Restructure as current-state reference:
- **Build**: keep VS/MSBuild/CMake commands; C++23; vcpkg manifest mode (`vcpkg.json`: libpqxx, sol2, nlohmann-json, lua); Linux (`build.sh`, Dockerfile, `mud.service`). Tests: the four real targets + what they exercise; note no test framework (ad-hoc mains).
- **Runtime env**: `MUD_DATABASE_URL` (fatal), `MUD_WORLD_SOURCE`, `MUD_ADMIN_TOKEN`/`MUD_ADMIN_PORT` (console, default 27016), `MUD_SCRIPTS_PATH`. Game TCP port 27015.
- **Data loading**: PostgresDatabase-only; world.entities doc model default + `legacy` branch; `MergeDocs` prototype inheritance; `Load*` inventory noting never-called loaders (`LoadClasses`, `LoadRaces`, `LoadBoards`, `LoadMailFor`); player persistence dual-write (`state` + legacy `data` JSONB).
- **Architecture**: `GameEngine::Update()` system order; one-liner per system (incl. CraftSystem, TargetingSystem, VisualStateSystem, RespawnSystem resource regrowth, WorldClimateSystem, AmbientAISystem, SaveSystem); dead stubs (`AbilitySystem.h`, `LookSystem.h`, `MenuCommandHandler.h`, `GMPCHandler.h`, `GMPCModules.h`).
- **Components**: group-header list + `ResourceComponents.h`; note `RoomComponents.h`/`ZoneComponents.h` outside the aggregate; keep existing exemptions note.
- **Lua**: `master_file.lua` discovery chain; hot-reload semantics (interactable/item scripts per-invoke; skills need restart — remove nonexistent `subskills.lua`); script dirs incl. `items/`, `skills/magic/`, `regions/generators/`; full binding list (`get_meta` wired, `magic_get_known`/`learn_magic`/`magic_set_state`, `deal_spell_damage`, `grant_skill_xp`, faction/shop/gold/quest); MetaRegistry ↔ `metaKeys.ts` sync; ScriptEventBridge table (add `SkillLevelUp`, `EntityDeath`, `FactionChange`); magic runtime (cast → `ExecuteCast` → `Circle.state`, grimoire); gathering/resource nodes; keep the still-true dead-bindings caveat (quiz/feats).
- **Networking**: raw TCP 27015; Telnet IAC + GMCP 201 (`TelnetCodec`); GMCP module catalog (`GMCPModules.h`) 3-way sync with gateway/client; gateway architecture (browser WS → gateway → plain TCP); `Colorize` codes incl. truecolor `{#RRGGBB}`/`&#RRGGBB`; AdminConsole.
- Keep still-accurate sections (interaction overrides, item slot ownership, ECS patterns, code style, warnings), fixing: Project Overview ("SQLite persistence" → Postgres), Database/SQL style (`SQLiteDatabase` → libpqxx prepared statements; SHA-256+salt still true).

### 2. `MudAdmin/AGENTS.md` — rewrite stale sections, keep accurate ones

- Fix URLs (no `/admin` prefix), real page tree with redirect stubs, editor dispatch list (8 specialized editors + generic `EntityDocEditor`).
- Editor architecture: 19 entity types, widget vocab + `glyph`/`span`/`mapValue:'fields'`; `EntityDocEditor` features; new `GlyphField`; `componentRegistry.ts` + `AdminComponentEditor`; `ansi.ts` incl. truecolor; `metaKeys.ts`/`AdminMetaEditor` (now only inside `AdminComponentEditor`).
- Server: entities API; new `/console` + `server/utils/console.ts` (TCP 27016, `MUD_ADMIN_TOKEN`); `ALLOWED_TABLES` = player-only; FK introspection replaced `column-refs.ts`.
- Migrations/snapshots: real `pg_dump`/`psql` mechanics, optional backup flag, `MUD_SNAPSHOTS_DIR`, synthesize/SIGNATURES.
- Nav: actual sidebar groups (World / Content / World tree / System).
- Wiki links: `resolveWikiId(value)` single-arg; 20-type union (`npc` alias, `resource`); search `VALID_TYPES` nuance.
- Demote composite-keys section to a legacy vestige note; rewrite "adding new content" around entity types + `entitySchemas.ts` instead of world tables.
- Remove seed-endpoint claim; update terrain section (truecolor).
- Keep: two-class tune/ship authoring, proxy workflow, VSCode+luac script workflow, one-way exits; trim layer-history gap lists to a short current "not yet implemented" list (mail/board runtimes, class/race bonuses, housing, guilds).

### 3. `MudClient/AGENTS.md` — expand thin file

Add: SPA mode (`ssr: false`) + `mudWsUrl` runtime config (`NUXT_PUBLIC_MUD_WS_URL`, default `ws://localhost:8443/ws`); envelope protocol summary + contract pointers (`docs/GMCP.md`, `gmcp.py`, `parseEnvelope` in `useMudSocket.ts`); `useGMCPStore` consumption pattern; `MudTerminal.vue` conventions (xterm + fit/web-links addons, local line editing, `renderIncoming` line-rewrite trick); `ZoneBadge`; classic Nuxt 3 root layout (no `app/` dir, contrast MudAdmin); Tailwind 3 + shadcn-vue; no test infra.

### 4. `mud-ws-gateway/AGENTS.md` — rewrite

Fix: aiohttp (not FastAPI/websockets), Python >=3.12, `uv run mud-gateway`. Add: module-role table; envelope protocol (4 server→browser channels, 2 browser→server, raw-text/binary fallbacks, `BrowserInputError` → `error` envelope); `telnet.py` byte-compat mirror of C++ `TelnetCodec` (GMCP=201, `"module" <json>` format); 22-module catalog 3-way sync; server-side subscription filtering by design; double GMCP greeting (both sides send WILL+DO) is expected; env config (`MUD_HOST/PORT`, `WS_HOST/PORT`, `LOG_LEVEL`, `IDLE_TIMEOUT_S`); `/health`; test conventions (echo-server fixture, e2e relay, pytest-asyncio auto) + ruff (line 100, isort, no mypy); fix cross-server note (counterpart is `MudClient/composables/`, not MudAdmin).

### 5. Root `AGENTS.md` — targeted edits

- Remove "The repo isn't a git repo right now anyway" from rule 2.
- Add short "Planned systems (not yet built)" section: item/magic pre+post verbs & rarities, resource rarities, chainable ground-placed magic circles, party system (NPC + player), fleshed-out quest system, finished admin + blobber-style client UIs, game website.
- Per-package list: gateway line "Python/FastAPI/uv" → "Python/aiohttp/uv".
- Note `npm run db:migrate` / `db:migrate:list` scripts exist; commands table stays otherwise as-is (user-maintained, current).

### 6. Dangling script cleanup (small code edits)

- Root `package.json`: remove `typecheck:admin` (MudAdmin has no typecheck script) and `db:import` (`scripts/sqlite-to-pg.mjs` deleted).
- `mud-ws-gateway/package.json`: fix `start` from stale `uv run uvicorn src.app:app` to `uv run mud-gateway` (will Read first).

## Not in scope (flagged as follow-ups)

`docs/GMCP.md`, root/gateway READMEs, and `ModularMudServer` legacy docs (`HYBRID_CLIENT_ARCHITECTURE.md`, `docs/items.md`) are also stale; duplicated test definitions in `mud-ws-gateway/tests/test_bridge.py`; junk files (`node_modules_sqlite_tmp`, `ClientConnection.exe`). Left untouched per scope decision.

## Verification

1. `rg -i "test_db_loaders|sqlite-to-pg|seedWorld|column-refs|subskills|CombatStateSystem|FastAPI|uvicorn|/admin/|typecheck:admin"` across the repo — confirm no stale references remain in AGENTS.md files or package.json (legacy docs excluded per scope).
2. `node -e "require('./package.json')"` style parse check (or `npm run build:gateway --dry-run`) to confirm edited package.json files are valid JSON.
3. `npm run typecheck:client` (cheap gate confirming nothing client-side broke — no client code changes expected).
4. Final read-through of each rewritten AGENTS.md for internal consistency (env vars, ports, type counts match across files: 27015 game / 27016 console / 8443 WS; 19 schema types / 20 wiki types).