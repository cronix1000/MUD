# Bug Fixes + Dead-Code Sweep

## Context

The codebase analysis surfaced 6 verified bugs (including a data-loss no-op on shutdown and two `ReferenceError` crashes) and ~2,500+ lines of verified-dead code across all four packages: unused one-shot transition scripts, dead factory loaders, empty placeholder files, dead gateway helpers, and a legacy raw-table stack superseded by the `world.entities` document model. This plan fixes the bugs and deletes the dead code with zero intended behavior change beyond the bug fixes themselves. User decisions: **full legacy table retirement** in MudAdmin, **delete** the Character.vue demo.

Note: several MudAdmin files (admin.vue, EntityDocEditor.vue, etc.) have uncommitted user changes — all edits to those files must be surgical `Edit`s on current disk state, never reverts.

---

## Part 1 — Bug fixes

### 1.1 `SaveAllPlayers()` no-op → real save on shutdown/admin save (data loss)
- `ModularMudServer/Src/Core/GameEngine.cpp:304-306`: implement the loop — iterate `sessions` (`Include/Core/GameEngine.h:58`, `unordered_map<int, shared_ptr<ClientConnection>>`), skip entries with `playerEntityID < 0`, call `saveSystem->SaveNow(client->playerEntityID)`. This mirrors the existing per-player pattern in `HandleDisconnect` (GameEngine.cpp:285) and `SaveNow` → `IDatabase::SavePlayer(int, GameContext&)` pulls components itself.
- Remove the now-misleading `SaveSystem::SaveAllPlayers` (declaration `Include/Systems/SaveSystem.h:18`, empty body `Src/Systems/SaveSystem.cpp:25-27`) and the unused `std::vector<EntityID> dirty` member (`SaveSystem.h:15`, never referenced by any method — the local in `SaveDirtyEntities` shadows it and stays).
- Callers in `Main.cpp:175` / `Main.cpp:319` call `engine->SaveAllPlayers()` and need no change.

### 1.2 RoomEditor map-tab crash
- `MudAdmin/app/components/admin/RoomEditor.vue:354-365`: delete lines 355-359 — the `const node = currentLayoutNode.value` guard references an identifier defined nowhere in the repo (sole occurrence), and `node` is never used (the filters below use `roomId.value`). The computed returns the incoming/outgoing exit filters directly.

### 1.3 PlayerFactory printf bug
- `ModularMudServer/Src/Factories/PlayerFactory.cpp:28`: `printf("[Factory] Error on name", username.c_str())` → add the `%s` format specifier.

### 1.4 Character.vue broken demo → delete
- Delete `MudClient/components/widgets/Character.vue` (template calls undefined `startDrag`/`endDrag`/`item`).
- Remove the demo block wrapping "Editable Card 1" from `MudClient/components/MudTerminal.vue:114-122`.
- Remove `"vue3-moveable"` from `MudClient/package.json:28`, then `npm install` to refresh the lockfile.

### 1.5 Gateway: malformed JSON forwarded as a game command + silent drops
Plain text forwarding is a supported flow (`test_text_round_trip` sends `"hello\n"`), so the fix distinguishes "plain text command" from "JSON that failed to parse":
- `mud-ws-gateway/src/mud_gateway/bridge.py:65-66`: when `parse_browser_envelope` returns `None` **and** the trimmed text starts with `{`, send `error_envelope("invalid browser envelope: malformed JSON")` back to the browser and `continue`; otherwise forward raw as today.
- `mud-ws-gateway/src/mud_gateway/session.py:142-172` (`feed_from_browser`): the four silent `return b""` branches (non-string text data :148-149, missing/empty module :156-158, unserializable GMCP data :161-165, unknown channel :171-172) now raise a new `BrowserInputError(ValueError)` with a descriptive message.
- `bridge.py`: add `except BrowserInputError as exc:` before the generic handler at :71 → `await ws.send_str(error_envelope(str(exc)))`; keep the generic `Exception` fallback unchanged.

### 1.6 Credential leak in logs
- `MudAdmin/server/utils/db.ts:33`: delete `console.log("url: "+ url)` (prints the `MUD_DATABASE_URL` including password on every pool init).

---

## Part 2 — Dead-code sweep

### 2.1 C++ factory file-path loaders (zero callers verified)
Delete definitions + header declarations:
- `MobFactory::LoadMobTemplatesFromJSON` — `Include/Factories/MobFactory.h:40`, `Src/Factories/MobFactory.cpp:13-30`
- `ItemFactory::LoadItemTemplatesFromJSON` — `ItemFactory.h:52`, `ItemFactory.cpp:11-28`
- `InteractableFactory::LoadInteractableTemplatesFromJSON` — `InteractableFactory.h:39`, `InteractableFactory.cpp:14-31`
- `SkillFactory::LoadSkillsFromJSON` — `SkillFactory.h:49`, `SkillFactory.cpp:10-27`

### 2.2 ScriptManager dead code (zero callers verified)
- `CallLua` — `Include/Scripting/ScriptManager.h:105`, `Src/Scripting/ScriptManager.cpp:674-677` (empty body)
- `BroadcastEvent` template — `ScriptManager.h:109-110`, `ScriptManager.cpp:572-577`
- Empty anonymous namespace `ScriptManager.cpp:518-520` (not the live one at :360)
- Commented-out loader block `ScriptManager.cpp:593-599` and line `:604`

### 2.3 Empty/placeholder files + build-file updates
- Delete fully dead: `Src/States/MenuManager.cpp`, `Include/States/MenuManager.h` (class referenced nowhere).
- Delete empty TUs (headers are live, stay): `Src/Core/GameState.cpp`, `Src/Components/PositionComponent.cpp`, `Src/Core/Registry.cpp`.
- Delete stray `ModularMudServer/.h` (one line, `#pragma once`; not in vcxproj).
- `ModularMudServer.vcxproj`: remove ClCompile entries at lines 189, 193, 196, 212 and ClInclude for `MenuManager.h` at line 397 (GameState.h at 352 stays).
- `ModularMudServer.vcxproj.filters`: remove matching entries at lines 124, 136, 145, 193, 739.
- CMakeLists uses `CONFIGURE_DEPENDS` globs — no edit needed.

### 2.4 One-shot transition scripts (cutover long finished)
- Delete: `scripts/sqlite-to-pg.mjs`, `scripts/cutover-data.sh` (broken — references non-existent `cutover.sql`), `scripts/one-time-rename-world-tables.sql`, `scripts/debug-terrains.cjs` (hardcoded DB password).
- Update `scripts/README.md`: remove the sqlite-to-pg table row (:15), transition narrative (:7-11), usage example (:24-31).
- Update root `AGENTS.md`: trim the legacy-SQLite/sqlite-to-pg transition-aid section accordingly.

### 2.5 Gateway dead helpers
- Delete `serialize_outbound_gmcp` (`gmcp.py:72-74`), `Decoder.text_bytes` (`telnet.py:132-133`), `escape_text` (`telnet.py:136-147`) plus its import (`tests/test_telnet.py:16`) and test `test_escape_text_doubles_0xff` (`tests/test_telnet.py:92-94`).
- Delete orphaned `mud-ws-gateway/src/mud_gateway/__pycache__/worlds.cpython-314.pyc`.

### 2.6 MudClient dead code
- Delete `components/Grid.vue` (empty template, unreferenced) and `composables/useCharPanel.ts` (never called).
- `composables/useMudSocket.ts`: delete `onRaw` and `onMessage` (interface :19-20, identical impls :160-167; zero consumers — real consumers use `onEnvelope`).

### 2.7 MudAdmin dead seed endpoints (zero references verified)
- Delete `server/api/terrains/seed.post.ts`, `server/api/terrains/seed-floors.post.ts`, `server/api/world/seedWorld.ts`.

### 2.8 Legacy table stack — full retirement
- `MudAdmin/server/utils/db.ts:6-29`: `ALLOWED_TABLES` shrinks to the 3 `player_*` tables (`player_players`, `player_items`, `player_known_recipes`); drop all 19 `world_*` entries.
- Delete `MudAdmin/app/utils/column-refs.ts` (covers only world_rooms/exits/spawns/zones) and remove its import + `getLogicalRef`/`isAutoManagedColumn` usages from `app/pages/[table]/index.vue:3` and the template/logic consuming them.
- `MudAdmin/app/layouts/admin.vue`: remove the "Legacy world tables" collapsible group (~:140-152) and the `rawTables`/`HIDDEN` computed (~:46-57) that only feed it — **surgical edits; this file has uncommitted user changes to preserve**. `playerTables` and the `/api/tables` fetch stay.
- Keep the 19 redirect-stub pages under `app/pages/world_*/`, `loot/`, `recipes/`, `world/` so old links still resolve to `/entities/*`.

### 2.9 Disk cleanup
- Delete `MudAdmin/MudAdmin/MudAdmin/.output` (~295 MB untracked, gitignored orphaned build output).

---

## Verification

1. **C++**: build via CMake (or MSBuild) per `ModularMudServer/AGENTS.md` — a clean compile proves every deletion was dead; briefly boot `mud-server.exe` to confirm startup.
2. **Gateway**: `cd mud-ws-gateway && uv run pytest` — `test_text_round_trip` must still pass (plain-text forwarding preserved); no test covers `feed_from_browser`'s old silent-drop behavior.
3. **MudAdmin**: `npm run build:admin` from repo root (canonical compile + typecheck gate).
4. **MudClient**: `npm run typecheck:client`; optional `npm run dev:client` smoke (terminal renders, plain text commands flow).
5. **Git review**: `git status` / `git diff --stat` to confirm only intended files changed and uncommitted user work in MudAdmin is intact.