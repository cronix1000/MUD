# AGENTS.md - Root Project Rules

This file is the single source of truth for AI coding agents working in this monorepo. **Read the per-package `AGENTS.md` before editing a specific server.**

## Repository Layout

```
/
├── package.json              # npm workspaces root (this file's parent)
├── game/                     # Lua game content scripts (consumed by the C# server)
├── MudServer/                # The game server (C#/.NET 10, ported from the archived C++ server) — dotnet, NOT an npm workspace
├── mud-ws-gateway/           # Python aiohttp WebSocket gateway — uv/pyproject
├── MudClient/                # Nuxt 3 player client (xterm.js UI)
└── MudAdmin/                 # Nuxt 4 admin UI (world-building + management)
```

`MudServer/` and `game/` are intentionally **excluded from npm workspaces**. The C++ server that used to live in the `ModularMudServer` submodule is retired: production runs the C# server, and the old C++ source lives on at `github.com/cronix1000/ModularMudServer`.

The Lua game content scripts live at `game/scripts/` (relocated from the submodule; the server reads them at boot, and `MudAdmin` edits/generates them in place). Build and test the server with `dotnet` — see `MudServer/AGENTS.md`.

## Build & Run Commands

| Task              | Command                          |
|-------------------|----------------------------------|
| Install all JS    | `npm install` (from repo root)   |
| Run all JS dev    | `npm run dev` (client + admin + gateway in parallel) |
| Run client dev    | `npm run dev:client`             |
| Run admin dev     | `npm run dev:admin`              |
| Run gateway dev   | `npm run dev:gateway`            |
| Build all JS      | `npm run build:all`              |
| Typecheck client  | `npm run typecheck:client`       |
| Run DB migrations | `npm run db:migrate` (list: `db:migrate:list`) |
| Build server      | `dotnet build MudServer/MudServer.sln` |
| Test C# server    | `dotnet test MudServer/MudServer.sln`  |
| Bring up Postgres | `docker compose -f docker/postgresql/docker-compose.yml up -d postgres` |
| Deploy prod       | push to `main`; CI builds `:prod` + `:beta` images, `scripts/deploy-remote.sh` runs on the VPS |

Pushing to `main` triggers `.github/workflows/build.yml` (builds five images, tags them `:prod` and `:beta`, pushes to GHCR) and then `.github/workflows/deploy-prod.yml` (calls `scripts/deploy-remote.sh` over SSH). The host Caddy serves four hostnames from `:443`/`:80`:

- `tower-mud.unlrealities.ca`        → `MudClient` (prod)
- `tower-admin.unlrealities.ca`      → `MudAdmin` (prod)
- `tower-mud-beta.unlrealities.ca`   → `MudClient` (beta stack, `--profile beta`)
- `tower-admin-beta.unlrealities.ca` → `MudAdmin` (beta stack, `--profile beta`)

Each app sits at the root of its own origin — no URL prefix, no `baseURL`, no `buildAssetsDir` hack. Add all hostnames as DNS A/AAAA records pointing at the VPS. Caddy auto-issues Let's Encrypt certs on first request.

`MudAdmin` has no `typecheck` script — its `npm run build` is the canonical compile + typecheck gate. Run `npm run build:admin` from the repo root.

## Workspace Naming

`MudClient` declares `name: "mudclient"` (lowercase) and `MudAdmin` declares `name: "MudAdmin"` (PascalCase). The root scripts target these names — **don't rename packages without updating `package.json` scripts at the root**.

## Database — Postgres everywhere

World content (regions, rooms, items, mobs, …) and player accounts live in a single Postgres 16 instance configured by `MUD_DATABASE_URL` (libpq-style URL; the role-level `search_path = world, players, _meta, public` is set by `docker/postgresql/init/00-bootstrap.sh` so unqualified table names resolve into the right schema without needing URL options).

The game server (`MudServer/src/MudServer/Database/PostgresDatabase.cs`) and the admin UI (`MudAdmin/server/utils/db.ts`) both connect through this URL. `mud-server`, `mud-admin`, and any future migration tool read **only** from Postgres at runtime. There is no SQLite fallback at runtime; if `MUD_DATABASE_URL` is unset, both services refuse to start.

The Postgres service lives in `docker/postgresql/docker-compose.yml` (included from the root compose). It bootstraps a single role (`mud_prod`) and database on first boot, with the password read from `docker/postgresql/pg.env`.

### Production conn strings — Pattern 1 (env file on disk)

This repo uses **Pattern 1**: secrets live in env files on the host (`docker/.env`, `docker/postgresql/pg.env`), never committed. Each consumer reads one `MUD_DATABASE_URL` env var at process start:

| Consumer | URL source |
|---|---|
| `MudServer` (local dev) | set `MUD_DATABASE_URL` in the shell before launching `MudServer.exe` |
| `mud-server` (deployed prod) | `docker-compose.yml` reads `MUD_DATABASE_URL` from `docker/.env` |
| `MudAdmin` (local dev) | `MudAdmin/.env` → `MUD_DATABASE_URL` |
| `mud-admin` (deployed prod) | `docker-compose.yml` reads `MUD_DATABASE_URL` |

Canonical URL shapes (no `?options=...` segment — the server (`PostgresDatabase.cs`) and `MudAdmin/server/utils/db.ts` set `search_path` per-connect, and the role default is set by `docker/postgresql/init/00-bootstrap.sh:60-61`):

```
# Local dev (Windows + SSH tunnel)
postgresql://mud_prod:<pw>@127.0.0.1:5432/mud_prod

# Prod on the VPS — the postgres container_name is `mud-postgres`
postgresql://mud_prod:<pw>@mud-postgres:5432/mud_prod
```

If you ever need options in a URL for a non-app consumer (psql, ETL), use `+` instead of `%20` for spaces — libpq doesn't decode `%20` inside `?options=...`:

```
postgresql://mud_prod:<pw>@127.0.0.1:5432/mud_prod?options=-c+search_path=world,players,_meta,public
```

**Rotation procedure:**
1. Edit `docker/postgresql/pg.env` on the VPS, set new `MUD_PROD_PASSWORD`.
2. `cd ~/postgre && docker compose restart postgres` to load the new password.
3. `cd ~/MUD && docker compose up -d --force-recreate mud-server mud-admin` to pick up the new `docker/.env` value.
4. Smoke: `docker logs --tail=20 mud-server | grep "Connected (search_path="`.

**Out of scope for now (deliberate tech debt):**
- Per-role unique passwords (currently `super_mud_pass_1` is reused across `mud_prod` and `POSTGRES_PASSWORD`). When Pattern 1 starts feeling cramped (3+ environments, ops team, compliance ask), promote to Pattern 2 (distinct passwords per role), then Pattern 3 (docker secrets / Vault).
- Auto-rotation. Manual for now.

### Local development DB access

Local development reaches the VPS Postgres through an SSH tunnel (host loopback `127.0.0.1:5432`). Full procedure, including the firewall/rationale, is in `scripts/postgres-connection.md`. The two things that bite newcomers most:

1. The server issues `SET search_path TO world, players, _meta, public` itself on every connect (`MudServer/src/MudServer/Database/PostgresDatabase.cs`). MudAdmin's pool does the same on each new client (`MudAdmin/server/utils/db.ts`). The role default is set by `docker/postgresql/init/00-bootstrap.sh` for fresh volumes and `01-search-path.sh` for existing ones. **None of the three need URL `?options=...`**. Note: when both URL options and the server/admin `SET` are present, the per-session URL option wins — so URLs should NOT include `?options=-c%20search_path=...`.
2. Each database has its own role: use the `mud_beta` role against `mud_beta` and the `mud_prod` role against `mud_prod` — `mud_prod` authenticates against `mud_beta` but has no schema grants there, so every loader silently returns 0 rows.

### Beta stack & content releases

Two databases, two stacks, one Postgres. **Prod** runs the `:prod` images against `mud_prod`; **beta** (compose `--profile beta`, gated on `MUD_DATABASE_URL_BETA` in `docker/.env`) runs the newest `:beta` images against `mud_beta`. Beta is the worldbuilding and playtesting surface — test characters live in `mud_beta` and can never affect prod players.

Content ships through the staged release flow (`MudAdmin/server/utils/release.ts`, the beta admin's `/release` page):

1. **Sync beta from prod** — copies `world.entities` prod→beta so beta starts from live content.
2. **Edit + test on beta** — worldbuild on `tower-admin-beta` (or localhost admin over the tunnel), playtest on `tower-mud-beta`.
3. **Release** — promotes every beta entity into prod (`world.entities` only, in one transaction), applies pending migrations to both DBs, takes a `mud.snap.pre-release.*.sql` backup first, and bumps the game version in `_meta._releases` (auto-increment + note; the row is mirrored into beta).
4. **Go live** — the prod server reads content at boot only, so restart it from the prod admin's `/console` when ready. Boot log shows `[FactoryManager] World content version: N`; admin `status` reports it too.

Player data (`players.*` schema) never crosses between databases in either direction. Rollback = restore the pre-release snapshot from `/snapshots` on the prod admin. `scripts/pg-sync-prod-to-beta.sh` is superseded by the Sync button.

## World content — document model (world.entities)

Static world content lives in `world.entities (entity_type, entity_id, doc JSONB, parent_id, mod_origin)`. One row per entity (`mob/goblin`, `room/floor1::3`, `quest/newbie_move`, …). The doc shape is what the server factories consume; `MudAdmin/app/utils/entitySchemas.ts` is the field registry that drives the generic editor (`/entities/{type}`).

- Adding a field = edit the doc (register it in `entitySchemas.ts` for a typed widget). No migration, no server change.
- Adding an entity kind = rows with a new `entity_type` + a schema entry. No DDL.
- Prototype inheritance: `parent_id` references another entity of the same type; the server loader merges parent then child (objects deep-merge, arrays/scalars replace).
- Promotion ladder for hot query paths: doc field -> expression index -> generated column. Migrations only for those.
- The server loads only the document model; the legacy `world_*` row tables and the `MUD_WORLD_SOURCE` switch are gone with the C++ server (any remaining empty tables are inert).
- Player state: `players.player_players.state JSONB` holds `{stats, body_mods, variables, inventory}`; the legacy `data` column is written in parallel during transition. `player_faction_standing` and `player_known_recipes` remain tables (independent per-key runtime update paths).

## Worldbuilding & admin responsibilities

The admin (`MudAdmin/`) is the source of truth for game-world content. It owns:

- Migrations (`MudAdmin/server/utils/migrate.ts`) — versioned DDL applied manually via `/_migrate` (or `npm run db:migrate`). Backs up the live database to `mud.db.snapshots/mud.snap.<ISO>.sql` via `pg_dump` before any change (backup optional, default on).
- Entity field registry — `MudAdmin/app/utils/entitySchemas.ts` drives the generic entity editor; new world content is entity types in `world.entities`, not new tables.
- Wiki links (`[[type:id]]`) — `MudAdmin/app/utils/wikiParser.ts`, `WikiIdInput.vue`, `WikiText.vue`, plus the `GET /api/search/entities` endpoint.
- Snapshots (`/snapshots`) — manual `pg_dump` files for human-driven rollback.
- Generator scripts for `instanced` regions — Lua files under `game/scripts/regions/generators/` edited in VSCode.

The server reads Postgres at boot (`MudServer/src/MudServer/Database/PostgresDatabase.cs`) and picks up Lua scripts on `ScriptManager.load_all_scripts` from `game/scripts/`. Any new column, table, or script convention must match across all three (admin ↔ DB ↔ server).

## Planned Systems (Not Yet Built)

The roadmap below is direction, not current state — nothing here exists in the engine yet. Check the per-package `AGENTS.md` for what actually ships today:

- Emergent capabilities from magic and items: pre-/post-verbs on items and spells, item rarities, resource rarities.
- Chainable magic circles — place circles on the ground and combine them into larger ones.
- Party system supporting both NPCs and players.
- Fleshed-out quest system (the current quest runtime is code-first via player JSON state).
- Finished UIs for admin and client; the client evolves toward a blobber-style layout with customizable menus.
- A public website for the game.

## General Rules for Agents

1. **Don't run destructive commands** (`rm -rf`, force pushes, hard resets) without explicit user confirmation.
2. **Don't commit** unless the user explicitly asks.
3. **Read before editing.** Always `Read` a file before `Edit`ing it.
4. **Match existing conventions.** Each subproject has its own `AGENTS.md` — follow it.
5. **Cross-server changes require care.** A change to the WebSocket protocol in `mud-ws-gateway/src/` must match the client in `MudClient/composables/` and the server in `MudServer/src/MudServer/Networking/`. A change to a wiki entity type must update `EntityType` + `ENTITY_COLORS` + `ENTITY_ICONS` + `knownTypes` in `MudAdmin/app/utils/wikiParser.ts`, plus the matching case in `buildHref()` (`MudAdmin/server/api/search/entities.get.ts`, including `VALID_TYPES`) and `entityHref()` (in `wikiParser.ts`).
6. **No emojis in code or commits** unless the user requests them.
7. **No comments added to code** unless the user requests them — code should be self-documenting.

## Adding a New Workspace

1. Create the package directory with its own `package.json`.
2. Add the directory name to the `workspaces` array in root `package.json`.
3. Add a `dev:<name>` / `build:<name>` script at root.
4. Create an `AGENTS.md` inside the new package mirroring the pattern used by `MudClient` or `MudAdmin`.

## Per-Package AGENTS.md

- `MudServer/AGENTS.md` — the C# game server: build/test commands, C++-to-C# mapping, porting rules, NLua host notes.
- `MudClient/AGENTS.md` — Vue/Nuxt client conventions, envelope protocol, terminal conventions.
- `MudAdmin/AGENTS.md` — Nuxt 4 admin conventions, entity document model and editors, wiki links, migrations, snapshots, server console.
- `mud-ws-gateway/AGENTS.md` — Python/aiohttp/uv conventions, envelope + telnet/GMCP protocol contracts.
