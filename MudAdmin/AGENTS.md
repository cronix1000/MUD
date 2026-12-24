# AGENTS.md - MudAdmin (Nuxt 4 Admin UI)

Admin / management UI for the MUD. Nuxt 4. Public-facing in prod (`tower-admin.unlrealities.ca`) — everything except the logon page requires a signed-in administrator account (see "Login & accounts" below). The server console page is additionally token-gated.

## Workspace Identity

- Package name: `MudAdmin` (PascalCase — referenced as such in root scripts).
- Workspace root: `MudAdmin/`.
- Nuxt 4 directory layout: pages/components/utils live under `app/`; server endpoints under `server/` (contrast with MudClient, which uses the classic Nuxt 3 root layout).

## Common Commands

| Task | Command |
|------|---------|
| Dev server | `npm --workspace MudAdmin run dev` |
| Build | `npm --workspace MudAdmin run build` |
| Generate static | `npm --workspace MudAdmin run generate` |

(From repo root, the shortcut is `npm run dev:admin` / `npm run build:admin`.)

No typecheck script — `npm run build:admin` is the canonical compile + typecheck gate. `vue-tsc -p tsconfig.json` misses template parse errors and does not cover `server/`; when iterating, two targeted checks catch more than the build does early:

- Templates compile: `node check-templates.mjs` equivalent — compile every changed `.vue` with `@vue/compiler-sfc` and flag unresolvable component tags (components auto-import as `Admin<Name>` from `app/components/admin/`, `Ui<Name>` from `app/components/ui/`; an unresolvable tag renders as an empty element silently).
- Server types: `npx vue-tsc --noEmit -p .nuxt/tsconfig.server.json` (run `npx nuxt prepare` first if `.nuxt` is stale).

## Conventions

- Nuxt 4 conventions (file-based routing in `app/pages/`).
- Server-side endpoints and DB utils live under `server/`.
- **No comments added to code** unless the user requests them.

## Look & feel — Windows 95 design system

The admin uses a retro **Windows 95** aesthetic. All of it lives in `app/Assets/style.css` as unlayered CSS after Tailwind — do not fight it with per-page Tailwind utilities for chrome.

- **Shell**: `.desktop` (teal) > `.app` (the window) > `.app-title` (title bar) + `.app-side` (sidebar) + `.app-main` (page) + `.statusbar` (cells with sunken boxes).
- **Windows/dialogs**: `.win`, `.win-title` + `.win-close`, `.overlay` (centered, click-self closes), `.dialog`, `.dialog-body`, `.dialog-actions`; toasts are small `.win` boxes (bottom-right, above the status bar).
- **Controls**: bare `input/select/textarea/button` are auto-styled; `button` gets the raised look, `.btn-primary` the black outline, `.btn-compact`/`.btn-link`/`.btn-danger`/`.btn-flat` are modifiers, `.is-toggled` is the pressed state, `is-invalid` marks bad fields. Prefer `UiButton` over raw `<button>` except in dense toolbars.
- **Surfaces**: `.panel`/`fieldset` (raised, with `legend`), `.raised` tiles, `.term` (mono on white, for JSON/terminal text), `.listview-box > table.listview` (Explorer-style grid), `.tree*` (sidebar tree), `.grid-table`, `.tab`/`.tabpane` (notebook tabs), `.notice` (+ `-error/-warn/-ok`), `.badge`, `.chip`, `.toolbar` (+ `.toolbar-sticky`), `.divider`, `.tile` (dashboard tiles), `.tile-chip` (painter tile palette).
- **Text colours**: `text-dim`, `text-navy`, `text-link`, `text-error`, `text-purple`; fonts: `font-ui` (Pixelated MS Sans Serif for chrome — the Win95 look), `font-mono` (Consolas) for data.
- Pixel-art SVG icons: `UiIcon` (16px: computer, chart, globe, folder, folderOpen, tree, document, map, palette, script, database, floppy, terminal, grid, gear, box, lock; 32px: error, warning, info, question, key). No icon libraries, no emojis.

## Routing

The admin is served at the root of its own origin (`tower-admin.unlrealities.ca` in prod) — there is **no `/admin` URL prefix** and no `app/pages/admin/` directory.

Live pages:

- `/login` — Win95-style logon dialog (uses `layout: false`); doubles as first-run setup when no administrator exists.
- `/` — dashboard: player_/world_ table link grid (from `/api/tables`).
- `/overview` — stat cards + regions (`/api/overview/stats`, `/api/entities/region`).
- `/users` — account management (list, create, change password/email, admin flag, delete).
- `/release` — staged content releases: diff beta vs prod, Sync beta from prod, Release to prod (version bump in `_meta._releases`). Only functional when `MUD_DATABASE_URL_PROD` is set (the beta admin; see "Releases" below).
- `/world/regions` — region cards + inline create (`POST /api/entities/region`).
- `/world/regions/{world}::{region}/map` — auto-laid-out room grid with mini layout previews, per-cell room creation, Export SVG.
- `/entities/{type}` — entity list page for all schema types (search/sort/paginate/duplicate/delete/bulk); terrain renders the palette view.
- `/entities/{type}/{id}` — **editor dispatch** (see below).
- `/[table]` and `/[table]/[id]` — generic raw-table browser (player tables; see `ALLOWED_TABLES`).
- `/scripts` — Lua browser, `luac -p` validation, `vscode://` deep links.
- `/snapshots` — create/restore/delete pg_dump snapshots.
- `/console` — live server console (token-authed TCP bridge to the C++ admin console).
- `/_migrate` — run pending migrations, synthesize, backup list.

Everything else under `world/`, `loot/`, `recipes/`, `world_mobs/`, `world_items/`, `world_interactables/`, `world_rooms/`, `world_zones/` is a **redirect stub** to the matching `/entities/*` route. Don't build on the stubs.

## World documents (`world.entities`)

All static world content lives in `world.entities (entity_type, entity_id, doc JSONB, parent_id, mod_origin)`. One row per entity; one `PUT` per save. The game server loads the same docs at boot.

### Editor architecture

- **Field registry** — `app/utils/entitySchemas.ts` is the single source of truth for the **19 entity types**: item, mob, interactable, resource, room, region, zone, terrain, dialogue, skill, skill_category, loot_table, recipe, quest, faction, class, race, shop, board. Each type has `sections` of field specs with a widget vocabulary: `text | textarea | number | bool | select | color | bgcolor | glyph | script | ref | wikitext | array | map | group | json`. Field extras: `label`, `help`, `required`, `min/max/step`, `span (1|2)`, `options`, `refType` (entity picker), `scriptKind` (Lua browse dir), `columns`, `mapKeyRefType`, `mapValue (number|text|json|fields)` + `mapValueFields`. Adding a field to the admin UI = adding a registry entry; unknown doc keys still round-trip via the Raw JSON tab and the "Extra keys" panel. The server validates API types against this registry (`isEntityType` is imported from the app utils).
- **Generic engine** — `app/components/EntityDocEditor.vue` renders any type from its schema: sectioned cards, widget dispatch, dirty guard + Revert, duplicate, Raw JSON tab with inline parse errors, parent_id picker with a resolved-merge preview matching `PostgresDatabase::MergeDocs` semantics (objects deep-merge, arrays/scalars replace), delete confirms that consult `[id]/references`.
- **Editor dispatch** — `app/pages/entities/[type]/[id].vue` branches to specialized editors for mob, item, loot_table, interactable, zone, dialogue, room, region; everything else (skill, skill_category, recipe, quest, faction, class, race, shop, board, terrain, resource) uses the generic `EntityDocEditor`. Unknown type -> 404.
- **Custom editors** load/save docs via `/api/entities/{type}/{id}`. `AdminRoomEditor` has tabs `Identity | Layout | Map | Exits | Spawns | Scripts | Advanced` (raw JSON lives inside Advanced) and saves **one `PUT` of the room doc** — exits and spawns live inside the doc. Room layout edit is lossless across resizes (the grid is the full source of truth; shrinking just clips the viewport). After save it runs **reciprocal exit sync** via `app/utils/reciprocalExits.ts` (pure, unit-tested): mirrors are added/removed on the neighbour rooms for new/removed two-way exits. Creating a room from the map (`useCreateRoom`) confirms, allocates a next-free id, links both sides and can warn that it replaces an existing exit. `AdminRegionEditor` edits floors (floor_tribe/biome_theme/floor_index/floor_meta/floor_settings) and floor_palette.
- **Create panels** — one config-driven `EntityCreatePanel.vue` (modal); per-type plugins: room next-free-room-id (`/api/rooms/next-free-id`), zone auto-numbering.
- **List pages** — `/entities/{type}` with pagination/sorting/search/row duplicate/bulk delete; terrain uses `listMode: 'palette'` (spreadsheet palette view, `app/components/TerrainPaletteView.vue`, with "Validate all layouts").
- **UI primitives** — `app/components/ui/` (`UiButton`, `UiPanel`, `UiTabs`, `UiDialog`, `UiToast`, `UiConfirmDialog`, `UiIcon`, `UiEditorBar`) + `useToast()` composable. Use these instead of hand-classed buttons/`confirm()`/ad-hoc error `<p>`s. `UiDialog` supports a `closable: false` prop for blocking dialogs.
- **Dirty-state composables** — `useDirtyGuard(dirty)` registers a leave guard (a getter, ref or computed — never a bare function) checked by the router's global `beforeEach`; `confirmLeave()` (also used by Log off) shows the Stay/Discard dialog. `useDraftDirty(() => [stateA, stateB])` snapshots state and exposes `dirty`/`markLoaded()`/`markRaw()`; **declare the state it closes over BEFORE the call** — its status-text `watchEffect` reads the dirty computed synchronously, and a forward reference throws "Cannot access X before initialization" at setup, killing the page. `markLoaded()` must also be destructured before the `watchEffect` that calls it.

### Components editor (`components_json`)

`app/utils/componentRegistry.ts` is the typed shape registry for entity `components_json` per archetype (`item | mob | room | interactable`): component specs with scalar/array fields, presets, and helpers. It mirrors the C++ factories (see help text citing `ItemFactory.cpp`, `InteractableFactory.cpp`, `WeaponComponent.h`). `app/components/admin/AdminComponentEditor.vue` renders it as typed cards: visible/present components, "+ Add component" chips, per-component presets, scalar field grids, `array<string>` editors (enum values / entity refs / free text), the `overrides` interaction-message editor, and an embedded `AdminMetaEditor` for `components.meta`. Unknown keys are preserved in a disclosure. Keep this registry in lockstep with the C++ component definitions.

### Glyphs

`app/components/admin/GlyphField.vue` powers the `glyph` widget (fields `char`, `char_secondary`, `char_tertiary` on item/mob/interactable/resource; terrain `symbol`). It keeps only the first code point, offers categorized Unicode palettes (flora, ore, water, runes, sigils, tools, alchemy, ...), and warns about glyphs that render 2 cells wide in a terminal (CJK/emoji) — those misalign map rows.

## Server

- **Entities API** — `server/api/entities/[type]/...`: `GET` list (`q`, `sort=id|name|updated`, `limit`, `offset`, returns `total`), `POST` create, `[id] GET/PUT/DELETE`, `[id]/references GET` (referenced-by scan), collection `DELETE` with `{ids}` for bulk.
- **Server helpers** — `server/utils/entities.ts` (`listEntities`, `countEntities`, `getEntity`, `upsertEntity`, `deleteEntity`, `deleteEntitiesBulk`). `upsertEntity` validates the parent chain (exists, no self-reference, no cycles) and stamps `mod_origin: 'admin'`. Do not write SQL against `world.entities` from pages; go through these or the API.
- **Console API** — `server/api/console/*` (`status`, `run`, `restart`) + `server/utils/console.ts`: token-authed TCP bridge to the C++ `AdminConsole` (`MUD_CONSOLE_HOST:MUD_CONSOLE_PORT`, default `127.0.0.1:27016`; token = `MUD_ADMIN_TOKEN` on both sides, sent as `x-admin-token` header). JSON-line protocol, 10s timeout.
- **Scripts API** — `GET /api/scripts/list?type=` accepts `room | quest | interactable | mob | system | skills | items | region` (plural dirs are mapped); `GET /api/scripts/root`; `POST /api/scripts/validate` (`luac -p`, path via `LUAC_PATH`).
- **Tables API** — `server/api/tables/*` for the generic raw-table browser. `ALLOWED_TABLES` in `server/utils/db.ts` is **player tables only**: `player_players`, `player_items`, `player_known_recipes`, `player_faction_standing`, `player_mail`, `player_board_post`. World content does NOT go through this path anymore — it goes through the entities API. Column metadata (incl. FK introspection for the create modal's ref selects) comes from Postgres `information_schema`; the old hand-maintained `app/utils/column-refs.ts` was deleted. `GET [table]` does the search server-side (`q` matches any column, ILIKE with `\ % _` escaped) plus ordered paging (`total` in the response); `GET [table]/[id]` fetches one row. Tables with a composite primary key need a spec in both `composite-key.ts` copies (`player_faction_standing` has one: `player_id::faction_id`); tables with **no** primary key (`player_known_recipes`) are listed read-only — the page shows a notice and hides New row/Edit/Delete. The sign-in cookie `mud_admin_session` is **not** sent to the C++ admin console token check — keep that token flow separate.
- Pool connects via `MUD_DATABASE_URL` and sets `search_path TO world, players, _meta, public` per client.
- **Release API** — `server/api/release/*` (`status` GET, `run` POST, `sync` POST) + `server/utils/release.ts`. Session-gated like every other `/api` route. `run` records the signed-in admin as `released_by`.

## Releases

The `/release` page ships beta world content to production. It only works when `MUD_DATABASE_URL_PROD` (the production database URL) is set — the deployed beta admin gets it from compose; local dev can set it in `MudAdmin/.env` (both DBs are reachable over the SSH tunnel on `127.0.0.1:5432`).

- **Status** — latest release + history from prod's `_meta._releases` (migration 32), pending prod migrations, and an entity diff (per-row `md5(parent_id || doc)` hashes of `world.entities` on both sides) shown as new/changed/removed counts.
- **Release** — `runRelease()` in `server/utils/release.ts`: `pg_dump`s prod's `world` + `_meta` schemas to `mud.snap.pre-release.{ISO}.sql` first (visible on `/snapshots`), applies pending migrations to beta then prod (via `runMigrationsOn(client)`), then in one prod transaction replaces every `world.entities` row with beta's and inserts the next `_meta._releases` version (auto-increment + optional note, mirrored into beta). **Player data (`players.*`) is never touched, and the prod server is not restarted** — the game reads content at boot, so go live by restarting prod from its own admin's `/console`.
- **Sync beta from prod** — same core reversed: backs up beta, replaces beta's entities with prod's, copies prod's release rows in. Discards unreleased beta edits.
- Release history/versions are per-database in `_meta._releases`; the C# server logs the version at boot (`[FactoryManager] World content version: N`) and reports it on admin console `status`.

## Login & accounts

Accounts live in **`players.users`** (`username` unique case-insensitively via `username_lower`, `password_hash`, `email` nullable, `is_admin` flag, `session_version`, timestamps) — created by migration 31 and auto-created by the server if missing, so a fresh deploy still offers first-run setup. The table is intentionally `users`, not `admin_users`: player accounts will be linked to these rows later; only rows with `is_admin` can open the admin.

- **Server** (`server/utils/adminAuth.ts` + `server/api/auth/*`): scrypt password hashing (`server/utils/password.ts`, format `scrypt$N$r$p$salt$key`); h3 signed-cookie sessions (`mud_admin_session`, secret from `MUD_ADMIN_SESSION_SECRET` — ≥32 chars or a random per-process fallback is used and everyone gets signed out on restart; lifetime `MUD_ADMIN_SESSION_HOURS`, default 12). Sessions store `{uid, v}` and are invalidated by bumping `session_version` (password change, admin flag change, delete). Login lockout: 10 wrong attempts per IP+username per 15 minutes (in-memory). First-run setup (`POST /api/auth/setup`) only works while no admin exists AND the request carries `MUD_ADMIN_TOKEN`; it creates the first admin. User management endpoints under `/api/auth/users` refuse to let you delete yourself, take away your own admin flag, or remove the last admin.
- **Middleware** (`server/middleware/admin-auth.ts`): every `/api/**` call requires a session except `login|logout|me|setup`; page requests (HTML) without a session redirect to `/login?redirect=<path>`; state-changing API calls with a foreign `Origin` header are refused (CSRF guard — the cookie is `sameSite=lax` too).
- **Client** (`app/composables/useAuth.ts`, `app/middleware/auth.global.ts`, `app/pages/login.vue`, `app/pages/users.vue`): `useAuth().load()` uses `useRequestFetch()` on the server so SSR carries cookies; the global route guard bounces anonymous users to `/login` and remembers the target. When a session ends while a page is open (restart without a configured secret, password changed elsewhere, timeout), the shell shows a **Session ended** dialog in place (`app/layouts/admin.vue`): re-entering the password signs you back in without navigating, so unsaved edits survive. It is detected on any in-app navigation attempt and by a 60-second visibility-gated check.
- Users page `/users`: listview with admin checkbox (own row protected), New user dialog, password/email dialog, delete confirm; "Log off" in the status bar asks Stay/Discard first if there are unsaved edits.

## Migrations

Database schema changes are versioned in `server/utils/migrate.ts` (31 migrations currently; `rewriteSql` rewrites SQLite-isms like AUTOINCREMENT -> IDENTITY and prefixes schemas). Visit `/_migrate` and click **Run pending** to apply. Each run:

1. Optionally (default on — the run endpoint accepts `{backup: boolean}`) `pg_dump`s the database to `snapshots/mud.snap.{ISO}.sql` (dir overridable via `MUD_SNAPSHOTS_DIR`).
2. Runs pending migrations inside one transaction; aborts on first failure (rolled back automatically).
3. Records applied versions in `_meta._migrations`.

Migrations are **never** auto-run on admin startup — you control when they execute. CLI: `node scripts/migrate.mjs` from the repo root (`--list --dry-run --synthesize --no-backup --skip=`), also wired as `npm run db:migrate` / `db:migrate:list`.

### Backfilling the applied log (synthesize)

If the schema was created by a different tool but `_meta._migrations` is empty, use **Synthesize** (button under the Pending section of `/_migrate`) or `node scripts/migrate.mjs --synthesize`. The synthesizer inspects the live schema for one key effect per migration (the `SIGNATURES` map in `migrate.ts`) and marks that migration as applied if the effect is present. It never re-runs DDL — it only backfills the bookkeeping. When adding a new migration to `MIGRATIONS`, also add a matching entry to `SIGNATURES`.

## Snapshots

`/snapshots` manages manual rollback files in `snapshots/` (name kept from the SQLite era — these are **pg_dump `.sql` files**, dir overridable via `MUD_SNAPSHOTS_DIR`):

- Create: `pg_dump --no-owner --no-privileges --clean --if-exists` -> `mud.snap.{ISO}.sql`.
- Restore: path-containment check, safety `pg_dump` to `mud.snap.pre-restore.{ms}.sql` first, then `psql --single-transaction --variable ON_ERROR_STOP=1 --file`.
- Delete: fs delete.

Pruning helper at the repo root: `npm run db:prune` (`scripts/prune-snapshots.sh`).

## Wiki links (`[[type:id]]`)

Symbolic cross-entity references in `description`, `loot_drop`, `template_id`, `target_room`, etc. Implementation in `app/utils/wikiParser.ts` + `app/utils/wikiId.ts` + `app/components/admin/{WikiIdInput,WikiText}.vue`.

- Syntax is decoration only — on save, `resolveWikiId(value)` strips the wiki wrapping so the doc stores the bare local id (`goblin`, `floor1::3`, etc.). There is no world prefix anymore (world_id columns were dropped).
- `WikiIdInput` is a single-line input with `[[` autocomplete. `WikiText` is a textarea with the same picker plus a clickable badge preview.
- Picker trigger regex: `/\[\[([a-z]+)?(:([^\]\n]*))?$/`. On `[[mob` it shows all mobs; `[[mob:g` filters to goblin; bare `[[` shows type chip-strip buttons.
- The `EntityType` union in `wikiParser.ts` has **20** types: the 19 schema types + `npc` (a display alias of `mob`). Type-aware search: `GET /api/search/entities?type=<type>&q=<query>` reads `world.entities`; its `VALID_TYPES` currently has 19 (includes `npc`, not yet `resource`); wildcard (no type) covers 9 common types. All hrefs point at `/entities/{type}/{id}`.
- Adding a new entity type: add to `EntityType` + `ENTITY_COLORS` + `ENTITY_ICONS` + `knownTypes` in `app/utils/wikiParser.ts`, plus `VALID_TYPES` in `server/api/search/entities.get.ts`, plus the schema entry in `entitySchemas.ts` (see also root `AGENTS.md` cross-server rule).

## Terrain & colors

- Terrain docs: `{symbol, name, description, color, bg_color, blocks_move, blocks_sight, move_cost}`. The server enforces `blocks_move` (movement), `blocks_sight` (Bresenham LOS fog in the grid), loads `description`/`bg_color`; `move_cost` is loaded but has no runtime consumer yet (no stamina pool). `examine <symbol-or-name>` describes a tile.
- Tiles are keyed by a **single char** `symbol` (the C++ side stores terrain as a `char`; ~90 usable symbols per world — reuse letters with different colors per world for more variety). The Layout tab uses `AdminLayoutPainter` (chip-strip + grid + column header row, 28x28 cells, 6px spawn dots) with a width-mismatch banner that one-click resizes.
- MUD color codes live in `app/utils/ansi.ts`: `&x`-style foreground, `{x`-style background, **plus truecolor** `&#RRGGBB` (fg) and `{#RRGGBB` (bg) with named truecolor presets. The C++ `TextHelperFunctions::Colorize` translates all of them to ANSI. Note `&w` is ANSI reset (not white) and `&D`/`&n`/`&o`/`&p` fold to nearest basic colors. `AdminAnsiColorSelect` renders these with a live swatch and accepts custom values.

## Legacy composite keys (vestige)

Many pre-`world.entities` `world_*` tables had composite PKs, encoded as `a::b` strings by `app/utils/composite-key.ts` and `server/utils/composite-key.ts` (both copies must stay in sync if touched). With migration 30 dropping the legacy world tables and `ALLOWED_TABLES` reduced to player tables, this machinery is mostly vestigial — it survives for id encoding in entity URLs (room ids are plain `region::room` strings) and the two `composite-key.ts` copies. Do not extend it for new world content; add an entity type instead.

## Navigation

The sidebar (`app/layouts/admin.vue`) groups:

- **World** — Overview, Regions, Terrain palette, Scripts
- **Content** — every `ENTITY_SCHEMAS` type in `CONTENT_ORDER` -> `/entities/{type}`
- **World tree** — `AdminWorldTree` (nested Regions > Zones > Rooms from `/api/nav/tree.get.ts`, which reads `world.entities`)
- **System** — Users, Release, Migrations, Snapshots, Server console, and the player tables list (from `/api/tables`, filtered `player_*`) -> `/{table}`

The status bar shows the page status text (left), the signed-in account + Log off (middle), and the DB connection state (right). New pages should add themselves to the sidebar if they belong in one of these groups.

## Script editing workflow

Editing is **always in VSCode** — the admin never writes Lua files.

1. In admin, find a script path in any Script tab.
2. Click **Open in VSCode** — fires a `vscode://file/...` deep link.
3. Edit, save. Interactable/item scripts hot-reload on next invocation; skill scripts need a server restart.
4. Click **Validate** in admin to confirm syntax via `luac -p`.

`MUD_SCRIPTS_PATH` env var overrides the default `../game/scripts`.

## World content & feature authoring

The admin is the source of truth for the static shape of the world; the MUD server reads Postgres on boot.

### Who ships features

| Class  | Who                | What they do                                            |
|--------|--------------------|---------------------------------------------------------|
| Tune   | world-builder      | Edit values on existing entity fields or `meta` keys    |
| Ship   | coder              | Add C++ hooks, Lua bindings, ECS components, migrations |

World-builders ship features by *tuning*. If a feature can't be expressed as a registered `meta` key or doc field, it's a coder feature.

### The proxy workflow (adding a feature)

1. **Can this be pure behavior?** — yes -> write a Lua script in `game/scripts/`. Stop here.
2. **Does it need per-entity variation?** — yes -> use `meta.*` in the entity's `components_json`. Lua reads via `get_meta(entity_id)`.
3. **Will many entities share the same per-entity variation?** — register the key in `app/utils/metaKeys.ts`. MudAdmin renders a typed widget (`AdminMetaEditor`, embedded in `AdminComponentEditor`). The C++ mirror (`MetaRegistry.h` in the archived `cronix1000/ModularMudServer` repo) used to be hand-maintained in sync; the C# `MetaRegistry` is authoritative now.
4. **Does it need a new game event?** — coder adds the hook to `ScriptEventBridge` + a C++ binding to publish it. Steps 2-3 then apply.
5. **Does it need to be queried in SQL or admin reports?** — promote the `meta` key to a typed column or a first-class doc field. Migration in `migrate.ts`, backfill, remove the meta read.

### When to create a new table

Only when the entity is a genuinely new noun the game doesn't track yet (and post-migration-30, prefer a new `entity_type` in `world.entities` over a new table whenever the content is world-static). Player-scoped runtime state may still warrant a real table (see `player_faction_standing`, `player_known_recipes`).

### Not yet implemented (known gaps)

- Mail *send* and board *post* runtimes (C++ loaders exist, no runtime)
- Class/race bonus application at level-up
- `world_quests` tables dormant — quests run code-first through the player JSON blob
- Player housing, guilds/clans
- `move_cost` on terrain (loaded, no stamina consumer)
