# AGENTS.md - MudServer (C# port of ModularMudServer)

The production game server. Behaviour-preserving port of the retired C++23 server in `ModularMudServer/` (archived; its history lives at `github.com/cronix1000/ModularMudServer`). The plan, the C++-to-C# file map, the phase checklists and the known-issues log live in `docs/plans/csharp-server-migration.md` at the repo root. Read that first, then this file.

## Workspace Identity

- Folder: `MudServer/` in the outer repo. Not an npm workspace.
- Runtime: .NET 10 (LTS), nullable enabled, invariant globalization. Not NativeAOT, because NLua needs reflection.
- Solution: `MudServer/MudServer.sln` (classic `.sln`; on the .NET 10 SDK `dotnet new sln` emits `.slnx`, so pass `--format sln`).
- Projects: `src/MudServer/` (the server executable) and `tests/MudServer.Tests/` (xUnit 2.9).
- Package: `NLua` 1.7.9, which resolves KeraLua 1.4.9 (native Lua 5.4 for win-x64 and linux-x64 among others).

## Common Commands

| Task | Command |
|---|---|
| Build | `dotnet build MudServer/MudServer.sln` |
| Test | `dotnet test MudServer/MudServer.sln` |
| Test one class | `dotnet test MudServer/MudServer.sln --filter "FullyQualifiedName~TelnetCodecTests"` |
| Run | `dotnet run --project MudServer/src/MudServer` (the entry point is a placeholder until Phase 3) |

## Layout

`src/MudServer/<Module>/` mirrors `ModularMudServer/Include/<Module>/` and `Src/<Module>/`: `Commands`, `Components`, `Core`, `Database`, `Factories`, `Networking`, `Scripting`, `States`, `Systems`, `Utils`, `World`. A folder appears when its first type is ported.

| C++ | C# |
|---|---|
| `Include/X/Foo.h` + `Src/X/Foo.cpp` | `X/Foo.cs` |
| A header that declares a cluster of small types (`EventBus.h`) | One file holding all of them |
| `namespace telnet` with constants and free functions | `static class Telnet` with the same member names |
| Free function (`DirectionToString` in `Direction.h`) | Static method on a `<name>Utils` class (`DirectionUtils`) |
| One global namespace reached through bare includes | One namespace per module folder, imported project-wide in `GlobalUsings.cs` |
| `using EntityID = int` | `global using EntityID = System.Int32` in `GlobalUsings.cs` |
| `T*` that may be null | `T?` |
| `std::unique_ptr` and `std::shared_ptr` | Plain references |
| `std::variant` payload | Abstract `record EventData` with `sealed record` subclasses, tested with `is` |
| `std::queue` behind a mutex | `Queue<T>` in a `lock` (`ThreadSafeQueue<T>`) |

A `using` alias does not cross assemblies, so the test project carries its own copy of `GlobalUsings.cs`.

## Porting rules

1. One C# file per C++ class, same module folder, same type, method and field names, even where they are lowercase (`view`, `run`, `CallDefferedCalls`).
2. Components are `sealed class` with public fields, so `GetComponent<T>()` keeps its pointer semantics.
3. `EntityID` stays a plain `int` allocated from 1 and never recycled. `view<T>()` returns the packed entity list with swap-on-remove.
4. Never mutate a pool while iterating it. `foreach` over `registry.view<T>()` throws if the loop body changes that pool; where the C++ body does so, iterate over `registry.view<T>().ToArray()`.
5. Keep `float` and `double` and every truncation and rounding point (`std::lround` becomes `Math.Round(x, MidpointRounding.AwayFromZero)`).
6. C++ lowercases and splits text byte by byte in ASCII. Use ASCII helpers only, never culture-aware casing.
7. `std::map` iterates sorted and becomes `SortedDictionary`. `std::unordered_*` has unspecified order and becomes `Dictionary` or `HashSet`; any order a player can see is compared against the C++ server.
8. Text crosses the socket as UTF-8 and is `string` inside. Wire-level packets are bytes, so `escapeText`, `buildNegotiation` and `buildGMCPSubneg` work on `byte[]`.
9. Startup order and the `GameEngine.Update()` system order are copied verbatim.
10. Stubs stay stubs, and features that are not wired up today stay unwired.
11. Code with no callers is not ported; the list is in the plan document.
12. Comments already in the C++ are carried over where they still describe the code; none are added. No emojis.
13. Log lines a human or a script relies on are kept byte for byte, including `[Postgres] Connected (search_path=`. Leftover `DEBUG:` traces are dropped.

## Lua host (Phase 4)

- Let NLua construct the state (`new NLua.Lua()`). Its `Init()` captures `getmetatable` and runs setup chunks that need the base library, so a state created with `new Lua(false)` and opened afterwards is left half-initialised and field access on exposed objects fails.
- `new NLua.Lua(LuaState)` is not usable with a fresh state: NLua assumes a `luanet` global table already exists, and that path never installs NLua's panic handler.
- To match the C++ library set (base, package, math, table, string), remove the others after construction: set `os`, `io`, `debug`, `coroutine` and `utf8` to nil, then drop the same keys from `package.loaded`.
- Set `lua.State.Encoding = Encoding.UTF8`; the default is ASCII.
- `UseTraceback` stays `false`: the C++ host has no traceback and `debug` is removed.
- Register bindings with `lua["name"] = delegate`. Lua functions arrive as `LuaFunction` and tables as `LuaTable`.
- C# members are visible to Lua under their C# names. The four sol2 usertypes (`Stats`, `SkillContext`, `InteractableContext`, `ItemScriptContext`) expose names such as `hp` and `Mana`, so they need adapter objects with exactly those member names.
- Scripts call `subscribe` while they load, so bindings must be registered before `master_file.lua` runs.
- `master_file.lua` calls `dofile("scripts/...")`; `ScriptManager` resolves those paths against the discovered scripts root's parent, so the server no longer depends on its working directory.

## Tests

- `TelnetCodecTests` ports `ModularMudServer/tests/test_telnet_codec.cpp` case for case.
- `RegistryTests`, `EventBusTests` and `TextHelperFunctionsTests` pin the ported semantics, including the quirks the port must keep (`"up"` parses to `Direction.North`, `&w` is reset).
- `LuaScriptsTests` runs the real scripts from `game/scripts/` under NLua. It is skipped when that folder is absent, and the master-file tests change the working directory for the reason above.
- Tests that need the database or the scripts are skipped, not failed, when the dependency is absent.
- When a test needs a raw `0xFF` byte, build it as a byte array: in C#, `"\xFF"u8` encodes the character U+00FF as two bytes.

## Cross-Server Notes

- The wire contract is unchanged. `MudClient`, `MudAdmin` and `mud-ws-gateway` are not modified; see `mud-ws-gateway/AGENTS.md` for the envelope protocol.
- The Lua scripts live at `game/scripts/` in the outer repo (relocated from the archived C++ submodule).
- Environment variables are the C++ server's: `MUD_DATABASE_URL`, `MUD_WORLD_SOURCE`, `MUD_ADMIN_TOKEN`, `MUD_ADMIN_PORT`, `MUD_SCRIPTS_PATH`. One addition arrives in Phase 3: `MUD_GAME_PORT` (default 27015, the port hardcoded in C++) so both servers can run side by side.
- Never point the C# server at production during the port. Use `mud_beta`, and take a snapshot first.
- See root `AGENTS.md` for project-wide rules.
