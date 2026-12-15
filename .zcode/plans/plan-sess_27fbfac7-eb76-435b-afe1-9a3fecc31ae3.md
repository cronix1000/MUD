## Context

Replicate the screenshot's `dig <direction>` mechanic: any player digs toward a direction with no existing exit ("solid rock"), which creates a fresh room at runtime, links it bidirectionally to the current room, and moves the player into it (the screenshot shows the new room's view immediately after each dig). Rooms are **ephemeral** — no DB persistence, gone on restart (user-approved). No coordinate system (every dig = a new room; user will add their own gating code later, e.g. stone-hardness checks and entity-based walls, so the handler must keep a clean guard section for that).

## Design

- New static command handler `DigCommandHandler` mirroring `MovementCommandHandler` (all-static, world access via `GameContext& ctx` argument).
- Room creation goes through `RoomFactory::CreateRoom(json)` (single sanctioned creation path, maintains `roomIdToEntity`). `World::roomFactory` is private, so add a lazy-init accessor.
- Dug room JSON: `name` "A freshly dug area", `description` "A freshly dug area.", `regionId`/`zoneId`/`zoneName` copied from the current room's `RoomIdentityComponent`, **`spawn: {x:0, y:0}` (required — rooms without a spawn are un-enterable per `WorldManager::HandleMacroMove`)**, `exits: { <reverse_dir>: <currentRoomId> }`. Explicit `id` from a static counter starting at 1,000,000 (above DB ids and the 10000+ instance range).
- Forward exit added by mutating the current room's `RoomExitsComponent` (`exits[dir] = RoomExit{dir, newRoomId}`); if the room has no exits component, `AddComponent` one.
- Movement reuses the existing pipeline: after linking, `ctx.registry->AddComponent<MoveIntentComponent>(client->playerEntityID, { dir })` — exactly what `HandleEast` does (`Src/Commands/MovementCommandHandler.cpp:68-73`). `MovementSystem` → `WorldManager::AttemptMove` finds the new exit, moves the player, publishes `RoomEntered`, and the client gets the room view automatically.
- Direction parsing: local alias map (`n/north, s/south, e/east, w/west, u/up, d/down`). NOT `TextHelperFunctions::StringToDirection` — it maps `up`→`North` (bug, `Include/Utils/TextHelperFunctions.h:14`); `HandleMove`'s local map (`MovementCommandHandler.cpp:26-33`) is the correct pattern to copy.
- Guards (the future extension seam for user's gating code): missing/unknown direction → usage message; exit already exists in that direction → "There is already a passage that way."; no player position/room → silent failure.
- `Exits:` line added to room views (screenshot shows it; server currently renders exits nowhere): `Exits: west, up` style, built from `RoomExitsComponent`. Also add an `exits` array to the `Room.Info` GMCP payload (`gmcp::Room_Exits` key already exists but is never sent).
- `inline const char* DirectionToString(Direction)` added to `Include/World/Direction.h` (correct up/down names) for the exits line. Do NOT touch the buggy `TextHelperFunctions` reverse map — `ParseExits` depends on its current behavior.

## Files

**New:**
- `Include/Commands/DigCommandHandler.h` — `static void RegisterAll(CommandRegistry&)` + private static `HandleDig` (mirror `Include/Commands/MovementCommandHandler.h`).
- `Src/Commands/DigCommandHandler.cpp` — registration `registry.Register("dig", HandleDig, PermissionLevel::Player)`; guard section; room creation + bidirectional link + `MoveIntentComponent`; success message "You dig <direction> into solid rock, opening a new chamber." via `client->QueueMessage` (ClientConnection.h:53).

**Modified:**
- `Include/World/World.h` / `Src/World/World.cpp` — public `RoomFactory& GetRoomFactory(GameContext& ctx)` with the same lazy-init pattern used in `World::LoadRegion` (World.cpp:51).
- `Src/Commands/CommandInitializer.cpp` — include + `DigCommandHandler::RegisterAll(registry);` (list at lines 12-21).
- `Include/World/Direction.h` — `DirectionToString` inline helper.
- `Src/Commands/LookCommandHandler.cpp` — `RenderRoomDescription` (lines 141-148): append `Exits: ...` line; needs a `FindRoomEntity` scan variant (existing `FindRoom` at lines 30-36 returns the component, not the entity) to fetch `RoomExitsComponent`.
- `Src/Systems/NetworkSystem.cpp` — `RoomEntered` listener (lines 11-43): append exits line to `consoleText`, add `exits` array to `roomInfo` JSON.
- Build files: register the new DigCommandHandler.cpp/.h in `ModularMudServer.vcxproj`, `.vcxproj.filters`, and `CMakeLists.txt` (Commands module already on include paths).

No changes needed in `WorldManager`, `MovementSystem`, climate, or scripts — new rooms are discovered by the existing registry scans, no `ScriptComponent` is safe (`MovementSystem` guards nullptr), and `regionId` needs no registration.

## Verification

1. Build: `cmake --build build --config Release` (or MSBuild Release).
2. Run server + connect (MudClient dev via `npm run dev:client`, or telnet).
3. In a normal room: `dig e` → "You dig east into solid rock..." then the new room view ("A freshly dug area." + "Exits: west"); `w` walks back; `dig e` again → a second new room (no dedup, as decided); `dig up`/`dig d` work.
4. Failure paths: `dig` with no args → usage; `dig e` where an exit exists → "There is already a passage that way."; `look` shows the Exits line on pre-existing static rooms too.
5. Restart server → dug rooms gone (ephemeral), static world intact.

Known limitation (accepted): a player who logs out inside a dug room and reconnects after a restart wakes in a void room until the world re-links — acceptable for the ephemeral phase.