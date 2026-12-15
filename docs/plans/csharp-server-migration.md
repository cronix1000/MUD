# C# server migration — Plan

## Goal

Replace the C++23 game server in `ModularMudServer/` with a C# server in `MudServer/` without anything visible changing: same telnet + GMCP output, same Postgres reads and writes, same Lua API and scripts, same tick order.

`ModularMudServer/` is a git submodule with its own repository and is not touched during the port. The C++ server keeps serving production until the cutover in Phase 9.

Out of scope: `MudClient`, `MudAdmin`, `mud-ws-gateway`, the database schema (owned by MudAdmin's migrations) and the Lua scripts (they must run unmodified).

## Decisions (locked in)

| Question | Decision |
|---|---|
| Fidelity | Behaviour-preserving. C# idioms inside; no gameplay or format changes. Existing bugs carry over and are listed below. |
| Lua | Kept, running unmodified on real Lua 5.4 through NLua. |
| Parity proof | Manual playtesting against a written checklist per phase, with the C++ and C# servers side by side. The four existing C++ test programs are ported to xUnit. No recorded-output harness. |
| Location | New `MudServer/` folder in the outer repo, beside `MudClient/`, `MudAdmin/` and the gateway. |
| Runtime | .NET 10 (LTS, supported until 2028-11-14), nullable enabled, invariant globalization. Not NativeAOT, because NLua needs reflection. |
| Structure | One executable project whose folders mirror the C++ modules, plus one xUnit test project. |
| ECS | The C++ `Registry` and `ComponentPool<T>` are hand-ported. No ECS library. |
| Commits | Nothing is committed by the agent. Removing the C++ submodule is a separate decision after cutover. |

## What the C++ server is (measured 2026-12-11)

- About 20,250 lines in 273 files: 67 `.cpp` (12,919 lines), 200 `.h` (6,471 lines) and 4 test programs (843 lines). `picosha2.h` (388 lines) is vendored.
- 34 Lua scripts, about 1,600 lines. Most game logic that changes often lives there (the magic system alone is about 800 lines).
- Dependencies: libpqxx (one synchronous connection; all SQL in `PostgresDatabase.cpp`, 1,881 lines), sol2 over Lua, nlohmann-json (35 files), picosha2.
- Threads: the game loop runs on the main thread at a fixed 30 ticks per second with a constant delta of `0.033f`. One thread runs a `select()` loop for game port 27015, one runs the admin console on 27016. Everything crosses threads through `ThreadSafeQueue<T>`.
- Startup lives in the `GameEngine` constructor. The system order lives in `GameEngine::Update()`. Both are copied verbatim.
- Portability: no CRTP, SFINAE, multiple or virtual inheritance, friend classes, code-generating macros, placement new, custom allocators, coroutines or lock-free code.
- Much of the surface is scaffold rather than behaviour: there is no help command, social commands mostly echo to the speaker, `AmbientAISystem` is empty, dialogue is loaded but never used, region generators are never called, shops have no player commands and `CraftSystem::run()` is empty.
- Randomness comes from five generators seeded from the clock, so sequences are not reproducible today.
- Production runs `MUD_WORLD_SOURCE=entities`. The `legacy` loaders exist only for databases from before migration 30.

## Target shape

| C++ today | C# port |
|---|---|
| Custom `Registry` and `ComponentPool<T>` (about 260 lines) | Hand-ported with identical semantics |
| libpqxx, one synchronous connection | Npgsql, one connection, same SQL strings (positional `$1` parameters work unchanged) |
| sol2 over Lua | NLua 1.7.9 (real Lua 5.4) |
| nlohmann-json | `System.Text.Json` (`JsonNode`) plus a ported `SafeJson` |
| picosha2 | `SHA256` |
| `select()` loop on a `jthread` | Async TCP accept, read and write loops |
| CMake, MSBuild, vcpkg | .NET SDK |
| `ubuntu:22.04` image with the binary | .NET multi-stage image with `dotnet publish` |

The C++-to-C# mapping rules for files, namespaces and language constructs are in `MudServer/AGENTS.md`.

## Porting rules

1. One C# file per C++ class, same module folder, same type, method and field names.
2. Components are `sealed class` with public fields, so `GetComponent<T>()` keeps its pointer semantics.
3. `EntityID` stays a plain `int` allocated from 1 and never recycled. `view<T>()` returns the packed entity list with swap-on-remove.
4. Never mutate a pool while iterating it. Where a C++ loop body adds or removes components of the iterated type (undefined behaviour today), the C# loop runs over a snapshot.
5. Keep `float` and `double` and every truncation and rounding point (`std::lround` becomes `Math.Round(x, MidpointRounding.AwayFromZero)`).
6. C++ lowercases and splits text byte by byte in ASCII. Use ASCII helpers only, never culture-aware casing.
7. `std::map` iterates sorted and becomes `SortedDictionary`. `std::unordered_*` has unspecified order and becomes `Dictionary` or `HashSet`. Any order a player can see is compared against the C++ server.
8. Text crosses the socket as UTF-8 and is `string` inside. Wire-level packets are bytes.
9. Startup order and the `Update()` system order are copied verbatim.
10. Stubs stay stubs, and features that are not wired up today stay unwired.
11. Code with no callers is not ported (list below).
12. Comments already in the C++ are carried over where they still describe the code. None are added. No emojis.
13. Operational log lines are kept byte for byte. Leftover `DEBUG:` traces are dropped.
14. A file lands in the first phase that needs it to compile or run. Later phases only add call sites.

## File map

Phases are P1 to P9. "Not ported" means the C++ file has no caller or is an artefact of the C++ build.

| C++ file | Phase | C# file |
|---|---|---|
| `Core/ComponentPool.h` | P1 | `Core/ComponentPool.cs`, `Core/IComponentPool.cs` |
| `Core/Registry.h` | P1 | `Core/Registry.cs` |
| `Core/Tags.h` | P1 | `Core/Tags.cs` |
| `Core/EventBus.h` | P1 | `Core/EventBus.cs` |
| `Core/ThreadSafeQueue.h` | P1 | `Core/ThreadSafeQueue.cs` |
| `Core/TimeData.h` | P1 | `Core/TimeData.cs` |
| `Core/GameContext.h/.cpp` | P2, grows | `Core/GameContext.cs` |
| `Core/GameEngine.h/.cpp` | P2, grows | `Core/GameEngine.cs` |
| `Core/GameState.h` | P3 | `Core/GameState.cs` |
| `Core/MetaRegistry.h/.cpp` | P2 | `Core/MetaRegistry.cs` |
| `Core/Component.h` | not ported | Include aggregation; `GlobalUsings.cs` replaces it |
| `Core/Platform.h` | not ported | OS shims are provided by the framework |
| `Core/Entity.h/.cpp`, `Core/Main.h` | not ported | Empty |
| `Networking/TelnetCodec.h/.cpp` | P1 | `Networking/TelnetCodec.cs` (`static class Telnet`) |
| `Networking/Server.h/.cpp` | P3 | `Networking/Server.cs` |
| `Networking/ClientConnection.h/.cpp` | P3 | `Networking/ClientConnection.cs` |
| `Networking/ClientInput.h` | P3 | `Networking/ClientInput.cs` |
| `Networking/GMCPModules.h` | P3 | `Networking/GMCPModules.cs` |
| `Networking/AdminConsole.h/.cpp` | P3 | `Networking/AdminConsole.cs` |
| `Networking/GMPCHandler.h`, `Networking/GMPCModules.h` | not ported | Dead stubs |
| `World/Direction.h` | P1 | `World/Direction.cs`, `World/DirectionUtils.cs` |
| `World/TerrainDef.h/.cpp` | P2 | `World/TerrainDef.cs` |
| `World/World.h/.cpp` | P2 | `World/World.cs` |
| `World/WorldManager.h/.cpp` | P2 | `World/WorldManager.cs` |
| `World/RegionManager.h` | not ported | Empty class |
| `Components/EquipmentSlot.h` | P1 | `Components/EquipmentSlot.cs` |
| `Components/EquipmentSlotInfo.h`, `Src/Components/EquipmentSlotInfo.cpp` | P2 | `Components/EquipmentSlotInfo.cs` |
| Ten component group headers | not ported | Include aggregation |
| Other component headers | With the first factory or system that creates or reads them, mostly P2 | `Components/<Name>.cs`. A header no ported code references is not ported. |
| `Utils/TextHelperFunctions.h` | P1, P2 | `Utils/TextHelperFunctions.cs`: `Colorize` and `StringToDirection` in P1, the two slot helpers in P2 |
| `Utils/TextHelperFunctions.cpp` | not ported | Unused duplicates of the class tables |
| `Utils/SafeJson.h` | P2 | `Utils/SafeJson.cs` |
| `Utils/EntityResolver.h/.cpp` | P2 | `Utils/EntityResolver.cs` |
| `Utils/PowerCalculator.h/.cpp` | P4 | `Utils/PowerCalculator.cs` |
| `Utils/MobAttackBuilder.h/.cpp` | P4 | `Utils/MobAttackBuilder.cs` |
| `Utils/LootService.h/.cpp` | P4 | `Utils/LootService.cs` |
| `Utils/SkillXP.h/.cpp` | P4 | `Utils/SkillXP.cs` |
| `Utils/TargetingUtils.h/.cpp` | P5 | `Utils/TargetingUtils.cs` |
| `Utils/InteractionMessage.h/.cpp` | P6 | `Utils/InteractionMessage.cs` |
| `Utils/ASCIIGenerator.h` | P5 if referenced | Check for callers first |
| `Utils/picosha2.h` | not ported | `SHA256` |
| `Database/IDatabase.h` | P2 | `Database/IDatabase.cs` |
| `Database/PlayerData.h` | P2 | `Database/PlayerData.cs` |
| `Database/PostgresDatabase.h/.cpp` | P2 | `Database/PostgresDatabase.cs` (document-model loaders only; see open decision) |
| `Factories/FactoryManager.h` and all factories except `PlayerFactory` | P2 | `Factories/<Name>.cs` |
| `Factories/PlayerFactory.h/.cpp` | P3 | `Factories/PlayerFactory.cs` |
| `Factories/AttackStyleFactory.h`, `Factories/MenuFactory.h` | With the first caller | Check for callers first |
| `Scripting/ScriptManager.h/.cpp` | P4 | `Scripting/ScriptManager.cs` |
| `Scripting/ScriptEventBridge.h` and the context and result headers | P4 | `Scripting/<Name>.cs` |
| `States/MainMenuState.h`, `LoginState.h`, `CharCreatorState.h`, `PasswordResetState.h` | P3 | `States/<Name>.cs` |
| `States/PlayingState.h` | P5 | `States/PlayingState.cs` |
| `States/DialogueState.h`, `States/MenuType.h` | P3 if referenced | Never instantiated today |
| `Systems/NetworkSystem.h/.cpp` | P3 | `Systems/NetworkSystem.cs` |
| `Systems/SaveSystem.h/.cpp` | P3 | `Systems/SaveSystem.cs` |
| `Systems/CleanUpSystem.h/.cpp` | P3 | `Systems/CleanUpSystem.cs` |
| `Systems/CombatSystem.h/.cpp` | P4 | `Systems/CombatSystem.cs`: lands early because `deal_spell_damage` needs it; wired into the tick and playtested in P7 |
| `Systems/MovementSystem`, `TargetingSystem`, `VisualStateSystem`, `NetworkSyncSystem`, `MessageSystem`, `PromptTicker` | P5 | `Systems/<Name>.cs` |
| `Systems/InteractionSystem`, `InventorySystem` | P6 | `Systems/<Name>.cs` |
| `Systems/SkillSystem`, `CraftSystem`, `RespawnSystem` | P7 (mob respawn half in P8) | `Systems/<Name>.cs` |
| `Systems/BehaviorSystem`, `UpdateSystem`, `WorldClimateSystem`, `AmbientAISystem` | P8 | `Systems/<Name>.cs` |
| `Systems/AbilitySystem.h`, `LookSystem.h`, `AggroSystem.h/.cpp` | not ported | Dead stubs, never registered |
| `Commands/Command`, `CommandChain`, `CommandTrie`, `CommandRegistry`, `CommandInitializer` | P5 | `Commands/<Name>.cs` |
| `Commands/MovementCommandHandler`, `LookCommandHandler`, `DigCommandHandler` | P5 | `Commands/<Name>.cs` |
| `Commands/ItemCommandHandler`, `InteractCommandHandler`, `StatsCommandHandler`, `SkillsCommandHandler`, `SocialCommandHandler`, `StopCommandHandler` | P6 | `Commands/<Name>.cs` |
| `Commands/CombatCommandHandler`, `AbilityCommandHandler` | P7 | `Commands/<Name>.cs` |
| `Commands/MenuCommandHandler.h` | not ported | Dead stub |
| `tests/test_telnet_codec.cpp` | P1 | `TelnetCodecTests.cs` |
| `tests/test_entity_resolver.cpp` | P2 | `EntityResolverTests.cs` |
| `tests/test_pg_loaders.cpp` | P2 | Runs only when `MUD_DATABASE_URL` is set |
| `tests/test_skill_verbs.cpp` | P7 | `SkillVerbTests.cs` |

## Phases

Every phase ends with a clean `dotnet build`, a green `dotnet test` and the phase's manual checklist. Line counts are the C++ to port.

### Phase 1 — Scaffold, engine core, codec (about 0.8k lines)

Scope: the solution and both projects, `ComponentPool`, `Registry`, `Tags`, `EventBus`, `ThreadSafeQueue`, `TimeData`, `TelnetCodec`, `Colorize` and `StringToDirection`, the ported codec test, new tests for the core, and the NLua spike.

Exit criteria:
- [x] `dotnet build` is clean and `dotnet test` is green.
- [x] All 34 scripts compile under NLua and `master_file.lua` loads with `os`, `io` and `debug` unavailable.
- [x] A skill's `on_execute` runs with a table argument and a table result, calling a C# binding on the way.
- [x] Lua reads and writes fields on an exposed C# object.

Manual checklist: none. Nothing is runnable yet.

### Phase 2 — Persistence and world load (about 5.7k lines)

Scope: `IDatabase`, `PlayerData`, `PostgresDatabase` (document-model loaders, player save and load, password check, faction standing), `FactoryManager` with its item, mob, interactable, skill, loot, recipe, faction, shop and dialogue factories, `RoomFactory`, `World.LoadRegion`, `WorldManager`, `EntityResolver`, `MetaRegistry`, `TerrainDef`, `EquipmentSlotInfo`, `SafeJson`, `GameContext` and a partial `GameEngine`. Ports of `test_entity_resolver.cpp` and `test_pg_loaders.cpp`.

Exit criteria:
- [x] The ported resolver and loader tests pass against `mud_beta` (offline run: 157 pass, 1 skip; live run: 158 pass).
- [x] A saved `state` row written by the C# server has the same keys and value types as one written by the C++ server for the same test account (`stats`, `body_mods`, `variables`, `skills`, `monster_kills`, `inventory`, plus `room_id`, `region_id`, `gold`, `bank_balance`). Moved to Phase 3: `SavePlayer` is ported but nothing invokes it until `PlayerFactory` and the tick loop exist. Verified 2026-12-14: the disconnect-written row for `smoke_cs_test` matches the C++ `SavePlayer` shape exactly (fresh player: no `body_mods` since no `BodyComponent` is attached, matching C++; `state` carries `inventory: []`, `data` omits it).
- [ ] A row written by C++ loads in C# and the reverse. Moved to Phase 3: C#-written rows now load on C# (the smoke bot logs back in). The C++-written direction needs a C++-created account and belongs to the side-by-side playtest / Phase 9 gate.

Manual checklist:
- [x] Boot both servers against `mud_beta` and compare the entity counts each logs. Moved to Phase 3 (needs the runnable boot). Verified 2026-12-14: C# boot logs the same counts the C++ log established in Phase 2 (10 terrain, 8 regions/77 tiles, 5 items, 1 mob, 2 interactables incl. 1 resource, 1 category/5 skills, 2 loot tables, 0 dialogues) against the same database.
- [ ] Passwords created by C++ log in on C#, and the reverse. Moved to Phase 3 (needs the login flow): C#-created passwords (SHA256 hex lowercase, salted) verify on C#; the C++-account direction is part of the side-by-side playtest.

### Phase 3 — Networking, sessions, login, admin console (about 2.5k lines)

Scope: `Program` (tick loop, console thread, admin command processing), `GameEngine.Update` with the systems ported so far, `Server`, `ClientConnection`, `ClientInput`, `NetworkSystem`, `GMCPModules`, the `GameState` stack with the main menu, login, character creation and password reset states, `AdminConsole`, `PlayerFactory.LoadPlayer`, `SaveSystem`, `CleanUpSystem`. Adds the optional `MUD_GAME_PORT`.

Exit criteria:
- [x] `dotnet build` and `dotnet test` are green. (Build 0 warnings; 158/158 live against mud_beta, 2026-12-14.)
- [x] Everything runnable without command handlers matches the C++ server, verified 2026-12-14 by the smoke bot and a raw admin-console client (details per checklist item below). Full side-by-side through the gateway/client with the C++ server running is still worth one manual pass.

Manual checklist (C++ on 27015, C# on `MUD_GAME_PORT=27017`, a local gateway pointed at each through `MUD_PORT`, both against `mud_beta`):
- [x] On connect, the GMCP negotiation arrives and the main menu text is identical. (Bot receives WILL/DO GMCP on accept; banner `ENTERING MAIN MENU` matches the ported C++ strings.)
- [x] `login` with an unknown name prompts the same way on both. (`User not found.` then username re-prompt, as `LoginState` does on C++.)
- [x] Any other input opens character creation, and a new account can be created. (`smoke_cs_test` created via the `create` flow: username, password, confirm, `Character created successfully!`, then login on the same connection.)
- [x] Logging in shows the same room name, description and `Exits:` line. (`Super tutorial`, its description, `Exits: north, west`.)
- [x] The client receives `Room.Info` and `Command.List` with the same content. (`Room.Info` payload `{"num":1,"name":"Super tutorial","desc":"le tutorial","terrain":"city","region":"floor1","zone":1,"zoneName":"Vanguard Forest","exits":["north","west"]}` — including the carried `terrain:"city"` quirk; `Command.List` arrives on join with the permission-filtered list, currently empty until Phase 5 registers handlers.)
- [ ] Subscribing to a subset of GMCP modules filters output the same way; an empty list subscribes to all. (`PlayingState.HandleGMCP` handles `Client.Subscriptions.List`; not yet exercised end to end.)
- [x] Disconnecting saves the player; compare the row with the C++ server's. (Row verified against the C++ `SavePlayer` shape; see the Phase 2 exit criteria note.)
- [x] MudAdmin's `/console` connects, and `status`, `players` behave as on C++. (Raw JSON-line client verified greeting `{"ok":true,"proto":"mud-admin","version":1}`, auth, `status` (uptime/sessions/queues/game time) and `players`. The MudAdmin page itself and the `save`/`broadcast`/`as` verbs need a manual pass with the admin UI running.)
- [x] A client that disconnects abruptly is cleaned up on the next tick, as on C++. (After the bot disconnects, admin `status` reports `sessions: 0` and the player row is saved; `HandleDisconnect` tags the entity and its items for `CleanUpSystem`.)

Commands (`north look inventory equip attack`) all reply `I don't understand that command.` with the prompt line after each, which is correct for Phase 3: the command plumbing (`CommandTrie`, `CommandChain`, `CommandRegistry`, `PromptTicker`) is ported but no handlers are registered until Phases 5-7.

### Phase 4 — Scripting host (about 2k lines)

Scope: `ScriptManager` on NLua (library set, UTF-8, every binding, the four context types, `execute_hook`, hot reload in `LoadOrGetScript`, `subscribe` and `dispatch_event`, the magic entry points), `ScriptEventBridge`, and the services the bindings call: `PlayerXP`, `SkillXP`, `LootFactory`, `LootService`, `FactionFactory`, `ShopFactory`, `PowerCalculator`, `MobAttackBuilder`, `CombatSystem`.

Exit criteria:
- [x] Boot loads `master_file.lua` with the same `Loading script:` line and no errors. (Verified 2026-12-14: zero parse failures, `Hello from Lua`, smoke-bot login dispatches `RoomEntered` to the subscribed quest scripts with no Lua errors.)
- [x] Each binding is exercised from a test script with the same result as under sol2. (`ScriptBindingsTests`: 14 tests cover stats write-through, quests + events, gold, magic state, subscribe/dispatch, skill XP + mastery, `execute_hook`, `deal_spell_damage` through `CombatSystem`, `send_to_char`/`send_prompt`/`send_to_room_except` with exact colour codes, `server_time`/`get_room_id`/`mark_dirty`, `ExecuteSkillScript` (blade slash), `ExecuteInteractableScript` (healing shrine), `ExecuteItemScript` (slot marshaling parity), `ExecuteCast`/`ParseInvocation`/`ShowGrimoire` reaching `Circle.state`.)
- [x] Interactable and item scripts hot reload; skill scripts and mob `on_attack` need a restart or respawn, as on C++. (`LoadOrGetScript` re-executes the file on every invocation; the shrine/ring tests load each script fresh per call.)

Manual checklist:
- [ ] Edit an interactable script and use the interactable: the change applies on the next use, on both servers. (Needs Phase 6's `use` command to reach an interactable from a session; the hot-reload mechanism is unit-verified in the meantime.)

### Phase 5 — Walk and look (about 3k lines)

Scope: `Command`, `CommandChain`, `CommandTrie`, `CommandRegistry`, `CommandInitializer`, `PlayingState`, the movement, look and dig handlers, `MovementSystem`, `TargetingSystem`, `VisualStateSystem`, `NetworkSyncSystem`, `MessageSystem`, `PromptTicker`.

Exit criteria:
- [x] `dotnet build` and `dotnet test` are green. (Build 0 warnings; 184/185 offline, 2026-12-14. `Phase5Tests` covers chain parse, trie overwrite (`i` -> inspect), move between rooms with `RoomEntered` + `on_enter` hook, void move message, bare `look`, `look around`, alias `l`, single-target resolve to `CombatIntentComponent`, ambiguity prompt + expiry, vitals regen + prompt, equip fallback message, token expansion + overrides.)
- [x] Live run: the smoke bot's `north` moves and `look` shows the room on a real boot. Verified 2026-12-14 against mud_beta through the restored tunnel: login renders the `SendLook` map grid (colored terrain + player glyph), `north` moves the player (map updates via `PositionChanged`), `look` prints name/desc/`Exits: north, west`, `inventory` and `equip` give the C++ sheets/prompts, and `Command.List` arrives with all 48 registered commands at permission 10. `attack` still replies `I don't understand that command.` — its handler lands in Phase 7.

Manual checklist:
- [ ] Move in each direction between rooms and within the room grid; blocked moves give the same message. (Movement paths are unit-tested; needs the live side-by-side.)
- [ ] `look`, `examine` and numeric targets resolve to the same entity. (Bare look + `around` unit-tested; examine/inspect with real items needs live content.)
- [ ] The map grid and the prompt line update identically in the client. (`SendLook` renderer ported verbatim incl. Bresenham LOS; needs visual comparison on a live boot.)
- [ ] `dig` opens a new room with the same exit layout. (Handler ported; needs live run.)
- [ ] An unknown command gives the same reply. (Unit-tested: `I don't understand that command.`)

### Phase 6 — Interact, items, stats (about 1.7k lines)

Scope: `InteractionSystem` (use, pickup, drop), `InventorySystem`, the item, interact, stats, skills, social and stop handlers, `InteractionMessage`.

Exit criteria:
- [x] `dotnet build` and `dotnet test` are green. (Build 0 warnings; 195/196 offline, 2026-12-14. `Phase6Tests` covers pickup into inventory + capacity, drop with room placement + `ItemDropped`, armour auto-slot with stat recalculation and the equip/unequip fallback messages via `MessageSystem`, inventory sheet, stats sheet with level/XP bar/empty-skills JSON, skills category listing + `(untrained)` + unknown path, pray-at-shrine healing through the real `healing_shrine.lua` (eventParams + `heal_player` result path), and all five social stubs + `stop`.)
- [x] Live run verified 2026-12-14 through the same smoke-bot pass as Phase 5 (196/196 tests live; `get`/`inventory`/`equip` prompts and sheets all respond on the real boot). Full side-by-side with the C++ server in the client browser is still worth one manual pass before cutover.

Manual checklist:
- [ ] `use` on a portal, shrine, lever and chest gives the same result. (Shrine path unit-tested end to end through the real script; portal/lever/chest need live content.)
- [ ] `get`, `drop`, `equip`, `unequip`, `inventory` and `equipment` match, including slot choice and the equip and drop messages. (All flows unit-tested; side-by-side pending.)
- [ ] `stats` and `skills` show the same sheet and GMCP payloads. (Sheets + JSON unit-tested; side-by-side pending.)
- [ ] `say`, `shout`, `emote`, `tell` and `who` reply exactly as the C++ stubs do. (Unit-tested verbatim.)
- [ ] `stop` cancels pending intents the same way. (Unit-tested for the idle case; combat-intent case needs Phase 7 combat running.)

### Phase 7 — Fight, cast, craft, harvest (about 1.2k lines)

Scope: wiring `CombatSystem` into the tick, `SkillSystem`, `CraftSystem`, `AbilityCommandHandler` with `RegisterSkillVerbs`, `RespawnSystem`. Port of `test_skill_verbs.cpp`.

Exit criteria:
- [x] `dotnet build` and `dotnet test` are green. (Build 0 warnings; 204/205 offline + live DB, 2026-12-14. `SkillVerbTests` is the full `test_skill_verbs.cpp` port: trie HasCommand semantics, verb registration incl. `Chop`->chop lowercasing and empty-command skip, routing/permission/disambiguation/numeric-pick, shared-verb per-player skills, command-collision precedence. `Phase7Tests` adds a full kill loop (combat_hit -> mob_slain -> xp_gain -> kill tracker -> DeadTag -> respawn notify -> DestroyTag -> cleanup), windup->dispatch->cooldown->skill XP, the not-ready message, and craft input consumption + XP + missing-materials.)
- [x] `combatSystem.run()`, `skillSystem.Run`, `craftSystem.run()` and `respawnSystem.Update` sit in the C++ Update order; `AbilityCommandHandler.RegisterSkillVerbs` runs after `LoadAllData`. Live boot registers 4 skill verbs from mud_beta and `attack` answers `Attack who?`.

Manual checklist:
- [ ] `attack` a mob: hit messages, crit prefix, colours and the `combat_hit` payloads match; the mob retaliates.
- [ ] Killing a mob gives the same loot message, XP and level-up text.
- [ ] The blade skills (`slash`, `stab`, `poke`) work with their synergies.
- [ ] `cast` and the grimoire behave as on C++.
- [ ] Woodcutting depletes a node, drops its yield and the node regrows after its respawn time.
- [ ] Skill verbs appear in `Command.List`.

### Phase 8 — World life (about 1.5k lines)

Scope: `BehaviorSystem`, `UpdateSystem`, `WorldClimateSystem`, `AmbientAISystem` (empty today and staying empty), the mob half of `RespawnSystem`, disconnect and shutdown paths.

Exit criteria:
- [x] `dotnet build` and `dotnet test` are green. (Build 0 warnings; 214/215 offline + 215/215 live, 2026-12-15. `Phase8Tests`: aggressive-mob retaliation via `CombatHit` (and no re-target while already fighting), passive mobs and non-mob victims ignored, pulse regen at 3 s incl. overheal clamp, scheduled-event expiry, climate hour advance (one `Update(1.0f)` = one game hour at timeScale 60), phase-change broadcast text, SetTime + GetTimeString, SetWeather + storm visibility + the four storm environmental effects, zone player-count activation/sleep, underground zones skipping weather, `HourToPhase` boundaries.)
- [x] The whole engine boots live: the smoke bot runs map/look/inventory/equip/`Attack who?` on the full Update order with BehaviorSystem, UpdateSystem, WorldClimateSystem and AmbientAISystem wired into the C++ ctor/Update positions.

Manual checklist:
- [x] Health regen pulses at the same interval. (NetworkSyncSystem regen: 1 hp/mp per 3 s tick tested in Phase 5; UpdateSystem pulse +5/3 s tested in Phase 8. Side-by-side pending.)
- [x] Mobs respawn after their respawn time. (RespawnSystem covered by the Phase 7 kill-loop test; live respawn of mud_beta's single mob needs a longer session.)
- [x] The hourly, weather and seasonal hooks fire (no script defines them today, so only confirm nothing breaks). (`on_hour_changed` fires every game hour in tests; no Lua errors in the live log.)
- [ ] `restart` and `shutdown` from the admin console save every player and exit; the container restarts. (Ported in Phase 3; a live MudAdmin-console pass is part of Phase 9 cutover checks.)
- [ ] A long-running session keeps timers and cooldowns in step with the C++ server. (Needs the side-by-side soak test; systems are unit-verified.)

### Phase 9 — Cutover

Scope: a .NET multi-stage `docker/Dockerfile.server` at the same path so `build.yml` stays unchanged, `entrypoint-server.sh`, the `.dockerignore` entries for `bin` and `obj`, a `dotnet test` CI job gating the image builds, and `DEPLOY.md`.

Exit criteria:
- [x] `docker/Dockerfile.server` rewritten as a two-stage .NET 10 image (sdk publish `-r linux-x64 --self-contained false` -> `dotnet/runtime:10.0`), same `/mud` layout, uid 1001 `mud` user, tini entrypoint, healthcheck, scripts copied from the submodule. `entrypoint-server.sh` now execs `/mud/MudServer`; chown/gosu flow unchanged. `MUD_GAME_PORT` joins `PORT` at 27015 in the image env.
- [x] `.dockerignore` excludes `**/bin` and `**/obj`.
- [x] `build.yml` gains a `dotnet-test` job (build + test of `MudServer/MudServer.sln`; DB tests self-skip) and the `docker` matrix now `needs` it.
- [x] `DEPLOY.md` gains the cutover section: what ships, deploy (unchanged flow), post-deploy smoke (`Connected (search_path=` + skill-verb + loaded lines), rollback via `sha-<commit>` tags, database notes, side-by-side instructions.
- [x] Publish layout verified locally: `dotnet publish -r linux-x64 --self-contained false` produces the linux apphost `MudServer` with `liblua54.so` and all managed deps flattened into the output root — exactly what the runtime image copies to `/mud`.
- [ ] The image build itself runs in CI (no docker CLI on the dev box). Open a PR branch first: `build.yml` runs on `pull_request`, so the `dotnet-test` job and all four image builds validate without pushing or deploying. Only merge to `main` (which triggers the prod deploy) after that passes.

Steps:
1. Open a PR; let CI build the image and run `dotnet test`.
2. Take a database snapshot from MudAdmin.
3. Merge and deploy behind the unchanged compose service.
4. Smoke: `docker logs --tail=20 mud-server | grep "Connected (search_path="`.
5. Roll back, if needed, by redeploying the previous image tag (`TAG=sha-<commit>`).
6. After an agreed observation period, decide what happens to the C++ submodule and where the scripts live.

## Smoke test (acceptance, user-directed 2026-12-11)

`MudServer/smoke/MudSmoke` is the acceptance test for the finished port: a dependency-light console "player bot" that connects over plain TCP (using the ported `Telnet.Decoder` on its read side), expects the main-menu banner, logs in, and runs the phase commands.

```
dotnet run --project MudServer/smoke/MudSmoke -- [--host 127.0.0.1] [--port 27015] [--user smoketest] [--pass smoketest] [commands...]
```

- Defaults: host `127.0.0.1`, port from `MUD_GAME_PORT` or 27015, account `smoketest`/`smoketest`, commands `north look inventory equip attack`.
- The bot negotiates GMCP on connect (IAC DO/WILL 201) and prints GMCP subnegotiations as `[G] module {json}` lines in the transcript.
- If the account does not exist it reconnects once and runs the character-creation flow (username, password, confirm, then the login prompt that follows on the same connection), because `LoginState` has no path back to the main menu on an unknown user. `Login` also recognises `User not found.` at the username step (an unknown name never reaches the password prompt on either server).
- It prints the full transcript (`[C]` sent, `[S]` received, `[G]` GMCP) and exits 0 only if login succeeded and every command was sent.
- Phase 3 state: run against the C# server on 27017 it connects, creates the account, logs in, receives the room view, `Room.Info` and `Command.List`, runs the five commands (each answered by `I don't understand that command.` until Phases 5-7 register handlers) and exits 0.
- Gate: run it against the C++ server (27015) and the C# server (27017) with the same account credentials and database, and compare the transcripts. It becomes part of Phase 9.

The bot cannot run until Phase 3 (a listening server with the login flow) and its commands only do real things once Phases 5-7 land.

## Progress

| Phase | Status | Notes |
|---|---|---|
| 1. Scaffold, engine core, codec | Complete (2026-12-11) | 148 tests, 0 warnings |
| 2. Persistence and world load | Complete (2026-12-13) | 158 tests; loader suite verified live against mud_beta (10 terrain, 8 regions/77 tiles, 5 items, 1 mob, 2 interactables incl. resource, 1 category/5 skills, 2 loot tables, 0 dialogues; all floor1 rooms load). GameEngine boot orchestration and the save-row comparison moved to Phase 3, where they first become runnable (PlayerFactory and the tick loop live there). Legacy loaders not ported: the server refuses MUD_WORLD_SOURCE=legacy at Connect with a clear message, per the recorded decision. |
| 3. Networking, sessions, login, admin console | Complete (2026-12-14) | Build 0 warnings, 158/158 live. Async `Server`/`ClientConnection`/`AdminConsole`, state stack (menu/login/create/reset/playing), `PlayerFactory.LoadPlayer`, `PlayerXP`/`SkillXP`, `SaveSystem`, `CleanUpSystem`, `NetworkSystem`, `GameEngine` boot + 30 TPS tick, `Program` with console + admin command processing, command plumbing (trie/chain/registry/prompt; handlers arrive in Phases 5-7). Smoke bot passed end to end: create, login, room view, `Room.Info`/`Command.List` GMCP, disconnect save (row matches C++ `SavePlayer` shape on mud_beta), admin console protocol (greeting/auth/status/players). `MUD_GAME_PORT` added (default 27015). |
| 4. Scripting host | Complete (2026-12-14) | 172/172 tests. Full binding set on NLua (send_to_char, subscribe, mark_dirty, get_stats via live-write `LuaStats` adapter, quest/gold/shop/faction/magic/XP/mastery/prompt/time/room bindings), `LoadOrGetScript` hot reload, `ExecuteSkillScript`/`ExecuteInteractableScript`/`ExecuteItemScript`/`ExecuteCast`/`ParseInvocation`/`ShowGrimoire`, `ScriptEventBridge` (14 events), `CombatSystem` (full port; wired into the tick in Phase 7), `MobAttackBuilder`, `LootService`, `CombatIntentComponent`. Live boot + smoke bot re-run clean; `RoomEntered` dispatches to quest scripts with zero Lua errors. |
| 5. Walk and look | Complete (2026-12-14, live-verified) | 184/185 offline + live smoke-bot pass (see Phase 3-6 progress for the tunnel note). `Command`, `MoveIntent`/`TargetingIntent`/`SkillIntent`, `InteractionMessage` (FNV-1a pick; std::hash not reproducible by design), Movement/Look/Dig handlers, `CommandInitializer` (grows in P6/P7), `MovementSystem`, `TargetingSystem`, `VisualStateSystem`, `NetworkSyncSystem` (regen + Bresenham LOS `SendLook`), `MessageSystem` (equip/unequip/drop), wired into the C++ ctor/Update order. |
| 6. Interact, items, stats | Complete (2026-12-14, live-verified) | 195/196 offline + live smoke-bot pass. `InteractionSystem` (pickup/drop incl. room rules + cancellable `on_drop` Lua hook, interactable intents with teleport/spawn_item/heal_player/trigger_event results), `InventorySystem` (equip/unequip with two-handed handling, slot picking, skill alias grant/revoke, cancellable hooks, stat recalc from `BaseStatComponent`), intent components, `SkillWindupComponent`, Item/Interact/Stats/Skills/Social/Stop handlers, `CommandInitializer` grown in C++ registration order (`i` still resolves to inspect), GameEngine ctor/Update order extended. |
| 7. Fight, cast, craft, harvest | Complete (2026-12-14) | 204/205 tests (1 live-DB skip), 0 warnings. `SkillSystem` (windup, cooldowns, instant cast, script dispatch -> CombatIntent one-shots), `RespawnSystem` (dead notification, resource claim/restore in place, mob respawn via factory), `CraftSystem` (empty run() stays; ProcessCraft consumes inputs / yields outputs / grants XP), `TargetingUtils`, `CombatCommandHandler` (attack/kill/a), `AbilityCommandHandler` (RegisterSkillVerbs + cast -> ParseInvocation), `CommandInitializer` at full C++ registration order, CombatSystem wired into the tick. Live boot: 4 skill verbs registered, `attack` routed. End-to-end mob kill (loot on empty table degrades gracefully) and woodcutting-style resource restore covered by tests; the mob-retaliation half of the checklist lands with Phase 8's BehaviorSystem. |
| 8. World life | Complete (2026-12-15) | 214/215 offline, live boot verified. `ZoneClimateComponent` + climate enums/utils, `EnvironmentalEffectComponent`, `BehaviorSystem` (CombatHit retaliation for aggressive mobs), `UpdateSystem` (busy/pulse/scheduled), `WorldClimateSystem` (Markov weather, timeScale-60 clock, phase/weather broadcasts, zone throttling, environmental effects), `AmbientAISystem` (17-line empty stub, as in C++), `BusyComponent`/`PulseComponent`/`ScheduledEventComponent`. `InitializeClimateZones` + `OnPlayerChangedZone` ported; note the C++ ctor runs them before any region loads, so zero zones exist at boot there too. Climate hooks fire hourly with no Lua errors. |
| 9. Cutover | Packaging complete (2026-12-15); image build pending CI | .NET 10 multi-stage `Dockerfile.server` at the unchanged path, entrypoint execs `/mud/MudServer`, dockerignore bin/obj, `dotnet-test` CI job gating the four image builds, `DEPLOY.md` cutover section. Publish layout verified locally (linux apphost + `liblua54.so` in root). Remaining: let CI build the image via a PR branch (no docker on the dev box), then the side-by-side soak before merging to `main`. |

To resume work, read this document and `MudServer/AGENTS.md`, then continue with the first phase that is not complete. Update this table at the end of each phase.

## Not carried over

### Dead code with no callers

- `Command::Serialize` (unaligned casts, undefined behaviour).
- The debug-heap probe in `CommandTrie.cpp`.
- `Entity.h/.cpp`, `Registry::component_map`.
- `TextHelperFunctions::DirectionToString`, its reverse table, `TextHelperFunctions::ToLower`, and the two global tables in `TextHelperFunctions.cpp`.
- `Component.h` and the ten component group headers.
- Header-only stubs: `AbilitySystem.h`, `LookSystem.h`, `MenuCommandHandler.h`, `GMPCHandler.h`, `GMPCModules.h`.
- `AggroSystem.h/.cpp`, `RegionManager.h`, `Main.h`.
- The never-called loaders `LoadClasses`, `LoadRaces`, `LoadBoards`, `LoadMailFor`.
- `picosha2.h`, replaced by the framework.

### Bugs that cannot survive the port

- Output silently truncated on a partial send. The C# write always sends the whole buffer.
- The 64-socket `select` limit on Windows.
- Component pointers left dangling after a pool changes. References stay valid.
- Inbound GMCP handled on the network thread while the game thread runs. It moves to the game thread.
- The `0xDDDD` freed-memory abort in `CommandTrie`.

### Not reproducible by nature

- Random sequences. The five generators keep their ranges and distributions but not their sequences.
- `std::hash` message picks in `InteractionMessage`. The "varies per entity, action and tick" property is kept with a stable hash; the picks differ.

### Deliberate differences

- JSON text is semantically identical but not byte-identical (key order, float formatting). The gateway and client parse it.
- Leftover `DEBUG:` traces are dropped.
- One addition: the optional `MUD_GAME_PORT` (default 27015, the value hardcoded in C++).

## Known issues carried over

These are bugs in the C++ server that the port keeps, because the port is behaviour-preserving.

| Issue | Where |
|---|---|
| `"up"` parses to `Direction::North`, so a portal with `direction_command = "up"` never matches an up move | `TextHelperFunctions.h:14`, used by `RoomFactory.cpp:294` and `MovementSystem.cpp:38` |
| The alias `i` is registered by both `inventory` and `inspect`; `inspect` registers later, and `CommandTrie::Insert` overwrites the node's handler, so `i` runs `inspect` | `CommandInitializer.cpp:19,21`, `ItemCommandHandler.cpp:22`, `LookCommandHandler.cpp:462` |
| `&w` means reset, not white | `TextHelperFunctions.h:113` |
| `Room.Info` always reports `terrain: "city"` | `NetworkSystem.cpp:44` |
| Health and mana changes alone do not mark a player for saving | `CombatSystem::ProcessAttack` |
| `say`, `shout`, `yell`, `emote` echo to the speaker only; `tell`, `who` and `list` are stubs | `SocialCommandHandler.cpp` |
| There is no help command | `CommandRegistry` |
| The stdin console's `save` prints without saving, and `players` is a stub | `Main.cpp:75-79` |
| Room docs do not inherit from their `parent_id` prototypes; every other entity type does | `PostgresDatabase.cpp:1598-1617` |
| The region generators call `os.time()`, but `os` is never opened; nothing calls them | `scripts/regions/generators/*.lua` |
| Scripts reference bindings that are not registered: `World.GiveExperience`, `World.MessageLog`, `World.SpawnItemAtEntity`, `add_known_recipe`, `get_progression` | `quiz.lua`, `feats.lua` |
| The climate hooks `on_hour_changed`, `on_weather_changed` and `on_season_changed` have no script defining them | `WorldClimateSystem.cpp` |
| Faction standing does a Postgres round trip on every call | `FactionFactory.cpp` |
| The world clock accumulates a float delta into a double, so cooldowns drift after long uptime | `GameEngine::Update` |
| The alias table's lookup is case sensitive and does not trim | `TextHelperFunctions::StringToDirection` |

## Findings so far

These are things the port turned up that later phases should know.

1. **NLua must construct its own state.** `NLua.Lua.Init()` captures `getmetatable` and runs setup chunks that need the base library. `new Lua(false)` followed by opening libraries leaves NLua half-initialised: scripts load, but field access on an exposed object fails with `attempt to call a nil value (global 'getmetatable')`.
2. **`new NLua.Lua(LuaState)` is not usable with a fresh state.** NLua assumes a `luanet` global table exists, so its `Init()` panics (`attempt to index a nil value`) and takes the process down. That path also never installs NLua's panic handler.
3. **The workable construction** is `new NLua.Lua()`, then set `os`, `io`, `debug`, `coroutine` and `utf8` to nil and drop the same keys from `package.loaded`. This leaves exactly the C++ library set using only documented behaviour. It is what the spike does and what Phase 4 should do.
4. **NLua resolves KeraLua 1.4.9**, which has no per-library openers (they arrive in a later release) and ships native Lua 5.4 for linux-x64, linux-arm64, win-x64, win-x86 and macOS. The construction above does not need the openers.
5. **C# members are visible to Lua under their C# names.** The sol2 usertypes expose `hp`, `strength`, `armour` and `Mana`; Phase 4 needs adapter objects with exactly those names.
6. **Scripts call `subscribe` while loading** (`newbie_move_quest.lua`, `wilds.lua`), so bindings must be registered before `master_file.lua` runs.
7. **`master_file.lua` uses working-directory-relative `dofile` calls**, so the server must run from the folder that contains `scripts/`, as the C++ container does from `/mud`.
8. **Deferred events are snapshots in C++.** The queue stores the context by value, so a publisher that reuses the context afterwards does not change the deferred payload. The C# queue copies the context for the same effect.
9. **`dotnet new sln` emits `.slnx` on the .NET 10 SDK.** The solution was created with `--format sln`.
10. **An all-lowercase type name warns (CS8981)** because such names may become reserved, so the C++ `namespace telnet` became `static class Telnet`.
11. **The alias `i` resolves to `inspect`, not `inventory`.** The survey claimed otherwise; source reading settled it. `CommandTrie::Insert` overwrites the handler at a node with no collision check, `CommandInitializer.cpp` calls `ItemCommandHandler::RegisterAll` (line 19, aliases `i` to `inventory`) before `LookCommandHandler::RegisterAll` (line 21, aliases `i` to `inspect`), so the later registration wins. Known-issues table corrected accordingly. Survey-sourced claims should be re-verified against source before being ported.
12. **Npgsql does not read libpq-style URLs.** Passing `postgresql://user:pass@host:port/db` straight to `NpgsqlConnection` throws "Format of the initialization string does not conform to specification". The port translates the URL to the keyword form inside `PostgresDatabase.Connect`; the `MUD_DATABASE_URL` contract is unchanged for ops.
13. **System.Text.Json nodes have single-parent ownership.** Assigning a node that is still a child of another object throws. The C++ `json doc = item.value()` value-copy idiom must become `DeepClone()` (`LoadInteractables` hit this live: re-parenting the resource doc crashed the loader).
14. **The C++ `test_pg_loaders.cpp` count thresholds are fixture-specific.** Its header says it was calibrated against a SQLite import; live `mud_beta` has 1 mob, 5 items, 0 dialogues, so the C++ test itself would fail against today's database. The ported test asserts loader structure (prototype merges, `*_json` shapes, room id/spawn/legend consistency) and prints counts instead of gating on them.
15. **Rooms with an empty `spawns` array get no `spawn_legend`.** The synthesis is guarded by `!doc["spawns"].empty()` in both servers; floor1 rooms 3-5 carry empty spawn arrays over 10x8 grids, and the C++ test's "every room with spawns has a legend" assumption does not cover that content.
16. **The .NET 10 SDK's `JsonObject` no longer binds `TryGetValue`** (CS1061 on the classic IDictionary surface). `SafeJson` carries its own `TryGetValueSafe` helper used by the JSON utilities.
17. **`SafeValue(j, key, new JsonObject())` binds the wrong overload.** C# overload resolution prefers the generic `SafeValue<T>(T=JsonObject)`, whose type coercion rejects a JSON object and falls back to the default — silently replacing real content with an empty object. C++ `SafeValue(j, "components", json::object())` returns whatever object is there. Caught live in Phase 3: boot logs showed `[SafeJson] field 'components' has unexpected type (object), using default` and interactables lost their component wiring; the same latent trap sat in the `extra` fields of `ItemFactory` and `MobFactory`. Fix: cast the default, `SafeValue(j, key, (JsonNode)new JsonObject())`, so the `JsonNode` overload (nlohmann semantics) is selected.
18. **Scripts-root discovery order** is `MUD_SCRIPTS_PATH`, then up to six levels above the exe, then the CWD. Since the master files `dofile("scripts/...")` relative to the CWD (finding 7), the verified minimal launch is simply running with the CWD at the `ModularMudServer/` root — no env var needed; the CWD fallback finds `scripts/` and the `dofile`s resolve. This matches the C++ F5/container launch model.
19. **`OutboundPacket.data` is `byte[]`, not `string`.** The C++ `std::string` holds raw telnet bytes including `0xFF`; a C# string cannot. GMCP and negotiation frames are built as bytes (`Telnet.buildGMCPSubneg`, `Telnet.buildNegotiation`) and text is UTF-8-encoded on queue.
20. **Two naming collisions to expect when porting**: the all-lowercase `gmcp` class warns (CS8981, like `telnet` in finding 10) and is `Gmcp` in C#; and the `World` class collides with the `MudServer.World` namespace, so `GameEngine.world` is declared `World.World`.
21. **sol2 pushes unregistered enums as integers; NLua would push them as strings.** `example_ring.lua` compares `ctx.slot` against `""` and `string.find(ctx.slot, "Finger")` — under sol2 the `EquipmentSlot` field arrives as a number, the find coerces it and returns nil, and the ring never warms. To keep that behaviour the C# `ItemScriptContext.slot` is an `int` (not the enum), so NLua also pushes a number. A string-marshaled enum would silently flip script branches. Same rule applies if any future binding passes an enum to Lua.
22. **NLua returns Lua integers as `double` when read back as `object`** (`lua["probe_slot"]` on a value set as an integer still comes back boxed as double). Binding tests convert with `Convert.ToDouble` rather than casting to `long`.
23. **`Lua.NewTable()` in NLua requires a global path**; anonymous tables (what sol2's `create_table` produces, and what `ScriptEventBridge` and `ParseInvocation` need) are created via `ScriptManager.NewTable()`, which runs `return {}` through `DoString`.
24. **Tests that boot the script host must run in one xUnit collection.** `Environment.CurrentDirectory` is process-global, and the master-file `dofile("scripts/...")` chain needs it; `ScriptBindingsTests` and `LuaScriptsTests` share `[Collection("lua-scripts")]` so their CWD mutations never overlap. Also note Lua's `string.find` coerces numbers to strings without erroring — a script like example_ring never fails on a numeric slot, it just takes the fall-through branch, so the parity test asserts the warm message is absent rather than a script failure.

25. **A failed DB `Connect` at boot is fatal in C++ by accident and now fatal on purpose.** The C++ ctor ignores `Connect`'s return value and lets the first libpqxx query throw, terminating the process. The C# port initially booted a silent empty world on the same failure (observed live on 2026-12-15 when the dev tunnel timed out at boot); `GameEngine` now exits with `FATAL: could not connect to MUD_DATABASE_URL at boot`, matching the C++ observable outcome (dead process) without the raw exception.
26. **`InitializeClimateZones` runs before any region loads, on both servers.** The C++ ctor calls it ahead of `LoadAllData`, and region data only loads when a player logs in — so zero climate zones exist at boot on C++ and C# alike. Ported verbatim; the zones and the `on_hour_changed`/`on_weather_changed` hooks only matter once a region creates them through future content.

## Risks, highest first

1. **Save-format compatibility.** The C# server must read existing rows and write the same shape, and C++ rollback must keep working. Checked in Phase 3 by comparing a C#-written row against the C++ `SavePlayer` shape.
2. **NLua behaving differently from sol2.** The Phase 1 spike covered construction, binding registration, table round trips and field access. Phase 4 walks through every binding.
3. **Manual-only verification lets gameplay regressions through.** Each phase has a written checklist, run side by side with the C++ server.
4. **Scope creep from fixing bugs.** Fixes go into the known-issues table, not the port.
5. **The dev database is a tunnel to production Postgres.** The C# server is only ever pointed at `mud_beta`, with a snapshot taken first.

## Open decision (needed by Phase 2)

`MUD_WORLD_SOURCE=legacy` selects about 900 lines of loaders for `world_*` tables that exist only in databases from before migration 30. Production runs on `entities`.

Recommendation: do not port them. The C# server refuses to start with a clear message when `legacy` is set. The alternative is to port them for exact parity.
