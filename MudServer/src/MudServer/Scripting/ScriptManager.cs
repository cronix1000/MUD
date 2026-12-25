using System.Text;
using NLua;

namespace MudServer.Scripting;

public sealed class ScriptManager : IDisposable
{
    public readonly Lua lua;
    public readonly Registry registry;
    public GameContext? gameContext = null;
    public readonly Dictionary<string, List<LuaFunction>> event_listeners = new();

    private string scriptsRoot = "";

    public ScriptManager(Registry r)
    {
        registry = r;
        lua = new Lua();
        lua.State.Encoding = Encoding.UTF8;
        lua.DoString("os, io, debug, coroutine, utf8 = nil, nil, nil, nil, nil");
        lua.DoString("package.loaded.os, package.loaded.io, package.loaded.debug, package.loaded.coroutine, package.loaded.utf8 = nil, nil, nil, nil, nil");
    }

    public void Dispose()
    {
        lua.Dispose();
    }

    public LuaTable NewTable()
    {
        return (LuaTable)lua.DoString("return {}")[0];
    }

    private static bool IsScriptsRoot(string directory)
    {
        if (string.IsNullOrEmpty(directory))
        {
            return false;
        }
        try
        {
            return File.Exists(Path.Combine(directory, "master_file.lua"));
        }
        catch
        {
            return false;
        }
    }

    private static string DiscoverScriptsRoot()
    {
        string? env = Environment.GetEnvironmentVariable("MUD_SCRIPTS_PATH");
        if (!string.IsNullOrEmpty(env) && IsScriptsRoot(env))
        {
            return Path.GetFullPath(env);
        }

        string baseDir = AppContext.BaseDirectory;
        string cwd = Environment.CurrentDirectory;
        foreach (string start in new[] { cwd, baseDir })
        {
            DirectoryInfo? directory = new DirectoryInfo(start);
            while (directory is not null)
            {
                string candidate = Path.Combine(directory.FullName, "game", "scripts");
                if (IsScriptsRoot(candidate))
                {
                    return Path.GetFullPath(candidate);
                }
                directory = directory.Parent;
            }
        }

        foreach (string root in new[] { baseDir, cwd })
        {
            string candidate = Path.Combine(root, "scripts");
            if (IsScriptsRoot(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        foreach (string start in new[] { cwd, baseDir })
        {
            DirectoryInfo? directory = new DirectoryInfo(start);
            while (directory is not null)
            {
                string candidate = Path.Combine(directory.FullName, "scripts");
                if (IsScriptsRoot(candidate))
                {
                    return Path.GetFullPath(candidate);
                }
                directory = directory.Parent;
            }
        }

        return "";
    }

    private void InstallDofileResolver()
    {
        string baseDir = Path.GetDirectoryName(scriptsRoot) ?? scriptsRoot;
        lua["__mud_scripts_base"] = baseDir.Replace('\\', '/');
        lua.DoString(
            "local base = __mud_scripts_base\n"
                + "__mud_scripts_base = nil\n"
                + "local raw_dofile = dofile\n"
                + "local function is_abs(path)\n"
                + "  return path:match('^[/\\\\]') ~= nil or path:match('^%a:[/\\\\]') ~= nil\n"
                + "end\n"
                + "dofile = function(path)\n"
                + "  if type(path) == 'string' and not is_abs(path) then\n"
                + "    local direct = base .. '/' .. path\n"
                + "    local fn, err = loadfile(direct)\n"
                + "    if fn then return fn() end\n"
                + "    local rooted = base .. '/scripts/' .. path\n"
                + "    local fn2 = loadfile(rooted)\n"
                + "    if fn2 then return fn2() end\n"
                + "    error(err, 0)\n"
                + "  end\n"
                + "  return raw_dofile(path)\n"
                + "end\n"
        );
    }

    private string ResolveScriptPath(string path, string kindDir)
    {
        if (path.Length == 0) return "";

        if (path.Contains('/') || path.Contains('\\'))
        {
            if (Path.IsPathRooted(path)) return path;
            return Path.Combine(scriptsRoot, path);
        }

        string withExt = path;
        if (withExt.Length < 4 || withExt.Substring(withExt.Length - 4) != ".lua")
        {
            withExt += ".lua";
        }

        if (kindDir.Length > 0)
        {
            string candidate = Path.Combine(scriptsRoot, kindDir, withExt);
            if (File.Exists(candidate)) return candidate;
        }

        string fallback = Path.Combine(scriptsRoot, withExt);
        if (File.Exists(fallback)) return fallback;

        return "";
    }

    public void init()
    {
        scriptsRoot = DiscoverScriptsRoot();
        if (scriptsRoot.Length == 0)
        {
            Console.Error.WriteLine("[ScriptManager] FATAL: scripts/ directory not found. Set MUD_SCRIPTS_PATH or run from a directory that has a reachable scripts/ folder.");
        }
        else
        {
            InstallDofileResolver();
            Console.Out.WriteLine($"[ScriptManager] Scripts root: {scriptsRoot}");
            string newPath = Path.Combine(scriptsRoot, "?.lua").Replace('\\', '/');
            if (lua["package"] is LuaTable package && package["path"] is string existing)
            {
                newPath += ";" + existing;
            }
            lua["package.path"] = newPath;
        }

        // Load the interactable scripts master
        {
            string p = ResolveScriptPath("interactables_master", "interactables");
            if (p.Length > 0)
            {
                LoadMaster(p);
            }
            else
            {
                Console.Error.WriteLine("[ScriptManager] interactables_master.lua not found.");
            }
        }

        // Load the skills scripts master
        {
            string p = ResolveScriptPath("skills_master", "skills");
            if (p.Length > 0)
            {
                LoadMaster(p);
            }
            else
            {
                Console.Error.WriteLine("[ScriptManager] skills_master.lua not found.");
            }
        }

        lua["send_to_char"] = (Action<int, string>)delegate (int player_id, string message)
        {
            ClientConnection? player = GetPlayer(player_id);
            if (player is not null)
            {
                player.QueueMessage(TextHelperFunctions.Colorize(message));
            }
        };

        lua["subscribe"] = (Action<string, LuaFunction>)delegate (string eventName, LuaFunction callback)
        {
            if (!event_listeners.TryGetValue(eventName, out List<LuaFunction>? callbacks))
            {
                callbacks = new List<LuaFunction>();
                event_listeners[eventName] = callbacks;
            }
            callbacks.Add(callback);
        };

        lua["mark_dirty"] = (Action<int>)delegate (int entity_id)
        {
            registry.AddComponent<PlayerDirtyComponent>(entity_id);
        };

        lua["get_stats"] = (Func<int, LuaStats?>)delegate (int entity_id)
        {
            StatComponent? stats = registry.GetComponent<StatComponent>(entity_id);
            return stats is not null ? new LuaStats(stats) : null;
        };

        lua["World_GrantExperience"] = (Action<int, int, string>)delegate (int player_id, int amount, string source)
        {
            GrantExperience(player_id, amount, source);
        };

        lua["World_AcceptQuest"] = (Action<int, string>)delegate (int player_id, string quest_id)
        {
            AcceptQuest(player_id, quest_id);
        };

        lua["World_ProgressQuest"] = (Action<int, string, string, int>)delegate (int player_id, string quest_id, string objective_id, int delta)
        {
            ProgressQuest(player_id, quest_id, objective_id, delta);
        };

        lua["World_CompleteQuest"] = (Action<int, string>)delegate (int player_id, string quest_id)
        {
            CompleteQuest(player_id, quest_id);
        };

        lua["World_IsQuestActive"] = (Func<int, string, bool>)delegate (int player_id, string quest_id)
        {
            return IsQuestActive(player_id, quest_id);
        };

        lua["get_meta"] = (Func<int, LuaTable>)delegate (int entity_id)
        {
            return JsonToLua(GetMetaForLua(entity_id));
        };

        lua["World_GetFactionStanding"] = (Func<int, string, int>)delegate (int player_id, string faction_id)
        {
            return GetFactionStanding(player_id, faction_id);
        };

        lua["World_AdjustFactionStanding"] = (Func<int, string, int, int>)delegate (int player_id, string faction_id, int delta)
        {
            return AdjustFactionStanding(player_id, faction_id, delta);
        };

        lua["World_GetGold"] = (Func<int, string, int>)delegate (int player_id, string slot)
        {
            return GetGold(player_id, slot);
        };

        lua["World_AddGold"] = (Func<int, int, string, int>)delegate (int player_id, int amount, string slot)
        {
            return AddGold(player_id, amount, slot);
        };

        lua["World_QuoteBuyPrice"] = (Func<string, string, int>)delegate (string keeper_id, string template_id)
        {
            return QuoteBuyPrice(keeper_id, template_id);
        };

        lua["World_QuoteSellPrice"] = (Func<string, string, int>)delegate (string keeper_id, string template_id)
        {
            return QuoteSellPrice(keeper_id, template_id);
        };

        lua["World_ShopBuy"] = (Func<int, string, string, int, bool>)delegate (int player_id, string keeper_id, string template_id, int qty)
        {
            return ShopBuy(player_id, keeper_id, template_id, qty);
        };

        lua["World_ShopSell"] = (Func<int, string, string, int, bool>)delegate (int player_id, string keeper_id, string template_id, int qty)
        {
            return ShopSell(player_id, keeper_id, template_id, qty);
        };

        lua["magic_get_known"] = (Func<int, LuaTable>)delegate (int player_id)
        {
            return GetMagicKnown(player_id);
        };

        lua["learn_magic"] = (Func<int, string, LuaTable>)delegate (int player_id, string magic_code)
        {
            return LearnMagic(player_id, magic_code);
        };

        lua["magic_set_state"] = (Action<int, LuaTable>)delegate (int player_id, LuaTable blob)
        {
            PlayerVariablesComponent? vars = registry.GetComponent<PlayerVariablesComponent>(player_id);
            if (vars is null)
            {
                registry.AddComponent(player_id, new PlayerVariablesComponent());
                vars = registry.GetComponent<PlayerVariablesComponent>(player_id);
            }
            if (vars is not null)
            {
                vars.stringVars["magic"] = LuaTableToJson(blob)?.ToJsonString() ?? "null";
            }
        };

        lua["get_mastery"] = (Func<int, string, int>)delegate (int player_id, string skill_key)
        {
            if (gameContext is null || gameContext.factories is null) return 0;
            int skill_id = gameContext.factories.skills.GetSkillID(skill_key);
            if (skill_id == -1) return 0;
            SkillHolderComponent? holder = registry.GetComponent<SkillHolderComponent>(player_id);
            return holder is not null ? holder.GetMastery(skill_id) : 1;
        };

        lua["grant_skill_xp"] = (Func<int, string, int, bool>)delegate (int player_id, string skill_key, int amount)
        {
            if (gameContext is null || gameContext.factories is null) return false;
            int skill_id = gameContext.factories.skills.GetSkillID(skill_key);
            if (skill_id == -1) return false;
            SkillXP.Grant(gameContext, player_id, skill_id, amount);
            return true;
        };

        lua["deal_spell_damage"] = (Action<int, int, float, string, string>)delegate (int source_id, int target_id, float multiplier, string damage_type, string verb)
        {
            gameContext?.combatSystem?.DealSpellDamage(source_id, target_id, multiplier, damage_type, verb);
        };

        lua["send_prompt"] = (Action<int>)delegate (int player_id)
        {
            ClientConnection? player = GetPlayer(player_id);
            if (player is not null)
            {
                PromptTicker.SendPrompt(player, registry.GetComponent<StatComponent>(player_id));
            }
        };

        lua["server_time"] = (Func<double>)delegate ()
        {
            if (gameContext is null || gameContext.time is null) return 0.0;
            return gameContext.time.globalTime;
        };

        lua["get_room_id"] = (Func<int, int>)delegate (int entity_id)
        {
            PositionComponent? pos = registry.GetComponent<PositionComponent>(entity_id);
            return pos is not null ? pos.roomId : -1;
        };

        lua["send_to_room_except"] = (Action<int, string>)delegate (int entity_id, string template_msg)
        {
            PositionComponent? src_pos = registry.GetComponent<PositionComponent>(entity_id);
            if (src_pos is null) return;
            string msg = template_msg;
            NameComponent? name = registry.GetComponent<NameComponent>(entity_id);
            if (name is not null)
            {
                int pos = msg.IndexOf("%s", StringComparison.Ordinal);
                if (pos >= 0) msg = msg.Remove(pos, 2).Insert(pos, name.displayName);
            }
            foreach (EntityID e in registry.view<ClientComponent>())
            {
                if (e == entity_id) continue;
                PositionComponent? otherPos = registry.GetComponent<PositionComponent>(e);
                if (otherPos is null || otherPos.roomId != src_pos.roomId) continue;
                ClientComponent? client = registry.GetComponent<ClientComponent>(e);
                if (client is not null && client.client is not null) client.client.QueueMessage(TextHelperFunctions.Colorize(msg));
            }
        };
    }

    private void LoadMaster(string path)
    {
        try
        {
            LuaFunction loaded = lua.LoadFile(path);
            loaded.Call();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Failed to parse {path}: {e.Message}");
        }
    }

    private LuaFunction? LoadOrGetScript(string path, string kindDir, string functionName)
    {
        string resolved = ResolveScriptPath(path, kindDir);
        if (resolved.Length == 0)
        {
            Console.Error.WriteLine($"[ScriptManager] Script not found: '{path}' (kind={kindDir})");
            if (scriptsRoot.Length > 0)
            {
                Console.Error.WriteLine($"[ScriptManager]   scriptsRoot = {scriptsRoot}");
            }
            return null;
        }

        // Always (re)load. The dofile chain in master files already loads
        // these at boot, and the global scope is idempotent for our scripts.
        // Re-running it per invocation is the hot-reload mechanism.
        LuaFunction loaded;
        try
        {
            loaded = lua.LoadFile(resolved);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[ScriptManager] Load failed: {resolved} : {e.Message}");
            return null;
        }

        try
        {
            loaded.Call();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[ScriptManager] Exec failed: {resolved} : {e.Message}");
            return null;
        }

        return lua[functionName] as LuaFunction;
    }

    private LuaTable JsonToLua(JsonNode? j)
    {
        LuaTable tbl = NewTable();
        if (j is not JsonObject o)
        {
            return tbl;
        }
        foreach (KeyValuePair<string, JsonNode?> pair in o)
        {
            JsonNode? val = pair.Value;
            if (val is null)
            {
                continue;
            }
            if (SafeJson.IsString(val))
            {
                tbl[pair.Key] = SafeJson.AsString(val);
            }
            else if (SafeJson.IsBoolean(val))
            {
                tbl[pair.Key] = SafeJson.AsBool(val);
            }
            else if (SafeJson.IsNumberInteger(val))
            {
                tbl[pair.Key] = (long)SafeJson.CoerceInt(val);
            }
            else if (SafeJson.IsNumberFloat(val))
            {
                tbl[pair.Key] = SafeJson.CoerceDouble(val);
            }
            else if (val is JsonObject)
            {
                tbl[pair.Key] = JsonToLua(val);
            }
        }
        return tbl;
    }

    public void execute_hook(string func_name, params object[] args)
    {
        if (func_name.Length == 0) return;

        if (lua[func_name] is not LuaFunction func)
        {
            return;
        }

        try
        {
            func.Call(args);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Lua Hook Error [{func_name}]: {e.Message}");
        }
    }

    public void execute_room_hook(string hook_name, string script_ref, params object[] args)
    {
        if (string.IsNullOrEmpty(script_ref))
        {
            return;
        }

        LuaFunction? func = null;
        string resolved = ResolveScriptPath(script_ref, "room");
        if (resolved.Length > 0)
        {
            func = LoadOrGetScript(script_ref, "room", hook_name);
        }
        else if (lua[script_ref] is LuaFunction globalFunc)
        {
            func = globalFunc;
        }
        else if (lua[hook_name] is LuaFunction hookFunc)
        {
            func = hookFunc;
        }

        if (func is null)
        {
            Console.Error.WriteLine($"[ScriptManager] Room hook '{hook_name}' not found: '{script_ref}'");
            return;
        }

        execute_hook(func, args);
    }

    public void execute_hook(LuaFunction? func, params object[] args)
    {
        if (func is null)
        {
            return;
        }

        try
        {
            func.Call(args);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Lua Runtime Error: {e.Message}");
        }
    }

    public void dispatch_event(string event_name, LuaTable data)
    {
        if (event_listeners.TryGetValue(event_name, out List<LuaFunction>? callbacks))
        {
            foreach (LuaFunction func in callbacks)
            {
                try
                {
                    func.Call(data);
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine($"Lua Event Error [{event_name}]: {e.Message}");
                }
            }
        }
    }

    public void load_script(string path)
    {
        try
        {
            LuaFunction loaded = lua.LoadFile(path);
            loaded.Call();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Failed to parse {path}: {e.Message}");
        }
    }

    public void load_all_scripts(string root_path)
    {
        try
        {
            string path = ResolveScriptPath("master_file", "");
            if (path.Length > 0)
            {
                Console.Out.WriteLine($"Loading script: {path}");
                load_script(path);
            }
            else
            {
                Console.Error.WriteLine("Script not found: master_file.lua (searched under scripts root)");
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Error scanning scripts: {e.Message}");
        }
    }

    public LuaTable ParseInvocation(int playerID, List<string> parameters)
    {
        LuaTable @out = NewTable();
        LuaTable? state = lua["Circle"] as LuaTable;
        LuaFunction? func = state?["state"] is LuaTable s ? s["parse_invocation"] as LuaFunction : null;
        if (func is null)
        {
            @out["error"] = "The circles are silent.";
            return @out;
        }
        LuaTable tbl = NewTable();
        for (int i = 0; i < parameters.Count; ++i) tbl[i + 1] = parameters[i];
        object[] result;
        try
        {
            result = func.Call(playerID, tbl);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[ScriptManager] parse_invocation error: {e.Message}");
            @out["error"] = "The working tangles in your mind.";
            return @out;
        }
        if (result.Length > 0 && result[0] is LuaTable ret) return ret;
        @out["error"] = "The working tangles in your mind.";
        return @out;
    }

    public bool ShowGrimoire(int playerID)
    {
        LuaTable? circle = lua["Circle"] as LuaTable;
        LuaFunction? func = circle?["state"] is LuaTable s ? s["show_grimoire"] as LuaFunction : null;
        if (func is null)
        {
            return false;
        }
        try
        {
            func.Call(playerID);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[ScriptManager] show_grimoire error: {e.Message}");
            return false;
        }
        return true;
    }

    public void GrantExperience(int playerID, int amount, string source)
    {
        if (gameContext is null) return;
        PlayerXP.Grant(gameContext, playerID, amount, source);
    }

    private sealed class QuestProgress
    {
        public SortedDictionary<string, int> jsonObjective = new();
    }

    private static bool ParseQuestProgress(string jsonStr, QuestProgress @out)
    {
        if (jsonStr.Length == 0) return true;
        try
        {
            JsonNode? j = JsonNode.Parse(jsonStr);
            if (j?["objectives"] is JsonObject objectives)
            {
                foreach (KeyValuePair<string, JsonNode?> pair in objectives)
                {
                    @out.jsonObjective[pair.Key] = SafeJson.CoerceInt(pair.Value!);
                }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string SerializeQuestProgress(QuestProgress qp)
    {
        JsonObject objectives = new();
        foreach (KeyValuePair<string, int> pair in qp.jsonObjective)
        {
            objectives[pair.Key] = pair.Value;
        }
        JsonObject j = new() { ["objectives"] = objectives };
        return j.ToJsonString();
    }

    private PlayerVariablesComponent? GetOrCreateVars(int playerID)
    {
        PlayerVariablesComponent? vars = registry.GetComponent<PlayerVariablesComponent>(playerID);
        if (vars is null)
        {
            registry.AddComponent(playerID, new PlayerVariablesComponent());
            vars = registry.GetComponent<PlayerVariablesComponent>(playerID);
        }
        return vars;
    }

    public LuaTable GetMagicKnown(int playerID)
    {
        PlayerVariablesComponent? vars = GetOrCreateVars(playerID);
        if (vars is null) return NewTable();

        if (!vars.stringVars.ContainsKey("magic")) CreateMagicBindings("v1", vars);

        try
        {
            return JsonToLua(JsonNode.Parse(vars.stringVars["magic"]));
        }
        catch
        {
            return NewTable();
        }
    }

    public LuaTable LearnMagic(int playerID, string magicCode)
    {
        PlayerVariablesComponent? vars = GetOrCreateVars(playerID);
        if (vars is null) return NewTable();

        if (!vars.stringVars.ContainsKey("magic")) CreateMagicBindings("v1", vars);

        JsonNode? magic;
        try
        {
            magic = JsonNode.Parse(vars.stringVars["magic"]);
        }
        catch
        {
            CreateMagicBindings("v1", vars);
            magic = JsonNode.Parse(vars.stringVars["magic"]);
        }
        magic ??= new JsonObject();

        if (magic["known"] is not JsonObject)
        {
            magic["known"] = new JsonObject();
        }
        magic["known"]![magicCode] = true;
        vars.stringVars["magic"] = magic.ToJsonString();

        return JsonToLua(magic);
    }

    private static void CreateMagicBindings(string version, PlayerVariablesComponent vars)
    {
        if (version == "v1" || version == "v2")
        {
            vars.stringVars["magic"] = "{\"v\":2,\"trees\":{},\"known\":{},\"slots\":{},\"practice\":{}}";
        }
    }

    public bool ExecuteCast(int playerID, int targetID, string incantation)
    {
        LuaTable? circle = lua["Circle"] as LuaTable;
        LuaFunction? func = circle?["state"] is LuaTable s ? s["attempt"] as LuaFunction : null;
        if (func is null)
        {
            Console.Error.WriteLine("[ScriptManager] Circle.state.attempt is not defined");
            return false;
        }
        object[] result;
        try
        {
            result = func.Call(playerID, incantation, targetID);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[ScriptManager] Cast error: {e.Message}");
            return false;
        }
        if (result.Length == 0 || result[0] is not LuaTable ret) return false;
        return TableGet(ret, "success", false);
    }

    public void AcceptQuest(int playerID, string questId)
    {
        if (questId.Length == 0) return;
        PlayerVariablesComponent? vars = GetOrCreateVars(playerID);
        if (vars is null) return;

        if (vars.stringVars.ContainsKey(questId)) return;

        QuestProgress qp = new();
        vars.stringVars[questId] = SerializeQuestProgress(qp);

        if (gameContext is not null && gameContext.eventBus is not null)
        {
            EventContext ctx = new() { data = new QuestEventData(playerID, questId, "", 0) };
            gameContext.eventBus.Publish(EventType.QuestAccept, ctx);
        }
    }

    public void ProgressQuest(int playerID, string questId, string objectiveId, int delta)
    {
        if (questId.Length == 0 || objectiveId.Length == 0 || delta <= 0) return;
        PlayerVariablesComponent? vars = GetOrCreateVars(playerID);
        if (vars is null) return;

        if (!vars.stringVars.TryGetValue(questId, out string? existing)) return;

        QuestProgress qp = new();
        if (!ParseQuestProgress(existing, qp)) return;
        qp.jsonObjective.TryGetValue(objectiveId, out int current);
        qp.jsonObjective[objectiveId] = current + delta;
        vars.stringVars[questId] = SerializeQuestProgress(qp);

        if (gameContext is not null && gameContext.eventBus is not null)
        {
            EventContext ctx = new() { data = new QuestEventData(playerID, questId, objectiveId, qp.jsonObjective[objectiveId]) };
            gameContext.eventBus.Publish(EventType.QuestObjectiveProgress, ctx);
        }
    }

    public void CompleteQuest(int playerID, string questId)
    {
        if (questId.Length == 0) return;
        PlayerVariablesComponent? vars = GetOrCreateVars(playerID);
        if (vars is null) return;

        if (vars.stringVars.TryGetValue(questId, out string? existing) && existing == "__completed__") return;

        vars.stringVars[questId] = "__completed__";

        if (gameContext is not null && gameContext.eventBus is not null)
        {
            EventContext ctx = new() { data = new QuestEventData(playerID, questId, "", 0) };
            gameContext.eventBus.Publish(EventType.QuestComplete, ctx);
        }
    }

    public bool IsQuestActive(int playerID, string questId)
    {
        PlayerVariablesComponent? vars = registry.GetComponent<PlayerVariablesComponent>(playerID);
        if (vars is null) return false;
        if (!vars.stringVars.TryGetValue(questId, out string? value)) return false;
        return value != "__completed__";
    }

    public bool IsQuestCompleted(int playerID, string questId)
    {
        PlayerVariablesComponent? vars = registry.GetComponent<PlayerVariablesComponent>(playerID);
        if (vars is null) return false;
        if (!vars.stringVars.TryGetValue(questId, out string? value)) return false;
        return value == "__completed__";
    }

    public JsonNode GetMetaForLua(int entityID)
    {
        MetaComponent? meta = registry.GetComponent<MetaComponent>(entityID);
        if (meta is null) return new JsonObject();
        return meta.meta.DeepClone();
    }

    public int GetFactionStanding(int playerID, string factionId)
    {
        if (gameContext is null || gameContext.factories is null) return 0;
        return gameContext.factories.factions.GetStanding(playerID, factionId);
    }

    public int AdjustFactionStanding(int playerID, string factionId, int delta)
    {
        if (gameContext is null || gameContext.factories is null) return 0;
        return gameContext.factories.factions.AdjustStanding(playerID, factionId, delta);
    }

    public int GetGold(int playerID, string slot)
    {
        if (gameContext is null || gameContext.factories is null) return 0;
        return gameContext.factories.shops.GetPlayerGold(playerID, slot);
    }

    public int AddGold(int playerID, int amount, string slot)
    {
        if (gameContext is null || gameContext.factories is null) return GetGold(playerID, slot);
        string key = slot.Length == 0 ? "gold" : slot;
        int current = gameContext.factories.shops.GetPlayerGold(playerID, key);
        int next = Math.Max(0, current + amount);
        gameContext.factories.shops.SetGold(playerID, next, key);
        return next;
    }

    public int QuoteBuyPrice(string keeperId, string templateId)
    {
        if (gameContext is null || gameContext.factories is null) return -1;
        return gameContext.factories.shops.QuoteBuyPrice(keeperId, templateId);
    }

    public int QuoteSellPrice(string keeperId, string templateId)
    {
        if (gameContext is null || gameContext.factories is null) return -1;
        return gameContext.factories.shops.QuoteSellPrice(keeperId, templateId);
    }

    public bool ShopBuy(int playerID, string keeperId, string templateId, int qty)
    {
        if (gameContext is null || gameContext.factories is null) return false;
        return gameContext.factories.shops.Buy(playerID, keeperId, templateId, qty);
    }

    public bool ShopSell(int playerID, string keeperId, string templateId, int qty)
    {
        if (gameContext is null || gameContext.factories is null) return false;
        return gameContext.factories.shops.Sell(playerID, keeperId, templateId, qty);
    }

    public SkillResult ExecuteSkillScript(string scriptPath, SkillContext ctx)
    {
        LuaTable? skills = lua["skills"] as LuaTable;
        LuaTable? skillTable = skills?[scriptPath] as LuaTable;
        LuaFunction? func = skillTable?["on_execute"] as LuaFunction;
        if (func is null)
        {
            Console.Error.WriteLine($"[LUA ERROR] No 'on_execute' in {scriptPath}");
            return new SkillResult { success = false };
        }

        // Convert C++ SkillContext to Lua table
        LuaTable ctxTable = NewTable();
        ctxTable["sourceID"] = ctx.sourceID;
        ctxTable["targetID"] = ctx.targetID;
        ctxTable["skillID"] = ctx.skillID;
        ctxTable["masteryLevel"] = ctx.masteryLevel;
        ctxTable["basePower"] = ctx.basePower;

        object[] result;
        try
        {
            result = func.Call(skillTable, ctxTable);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[LUA ERROR] Skill execution failed: {e.Message}");
            return new SkillResult { success = false };
        }

        if (result.Length > 0 && result[0] is LuaTable tbl)
        {
            SkillResult res = new();
            res.success = TableGet(tbl, "success", false);
            res.actionType = TableGet(tbl, "actionType", "none");
            res.magnitude = TableGet(tbl, "magnitude", 0.0f);
            res.damageType = TableGet(tbl, "damageType", "physical");
            res.dataString = TableGet(tbl, "dataString", "attacked");

            if (tbl["addedTags"] is LuaTable tagsTbl)
            {
                foreach (KeyValuePair<object, object> pair in tagsTbl)
                {
                    if (pair.Value is string tag)
                    {
                        res.addedTags.Add(tag);
                    }
                }
            }
            return res;
        }

        return new SkillResult { success = false };
    }

    public InteractableResult ExecuteInteractableScript(string scriptPath, string functionName, InteractableContext context)
    {
        LuaFunction? func = LoadOrGetScript(scriptPath, "interactables", functionName);
        if (func is null)
        {
            Console.Error.WriteLine($"[LUA ERROR] No '{functionName}' for script: {scriptPath}");
            return new InteractableResult { success = false };
        }

        // Execute with Context
        object[] result;
        try
        {
            result = func.Call(context);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[ScriptManager] Interactable script error: {e.Message}");
            return new InteractableResult { success = false };
        }

        // Unpack Result
        if (result.Length > 0 && result[0] is LuaTable tbl)
        {
            InteractableResult res = new();

            res.success = TableGet(tbl, "success", false);
            res.actionType = TableGet(tbl, "actionType", "none");
            res.message = TableGet(tbl, "message", "");
            res.roomMessage = TableGet(tbl, "roomMessage", "");

            // Teleport data
            res.targetRoomID = TableGet(tbl, "targetRoomID", -1);
            res.targetX = TableGet(tbl, "targetX", -1);
            res.targetY = TableGet(tbl, "targetY", -1);

            // Item spawning
            res.spawnItemID = TableGet(tbl, "spawnItemID", "");
            res.spawnX = TableGet(tbl, "spawnX", -1);
            res.spawnY = TableGet(tbl, "spawnY", -1);

            // Event triggering
            res.eventName = TableGet(tbl, "eventName", "");
            res.newState = TableGet(tbl, "newState", "");
            res.consumeOnUse = TableGet(tbl, "consumeOnUse", false);

            // Parse event parameters array
            if (tbl["eventParams"] is LuaTable paramsTbl)
            {
                foreach (KeyValuePair<object, object> pair in paramsTbl)
                {
                    if (pair.Value is string param)
                    {
                        res.eventParams.Add(param);
                    }
                }
            }

            return res;
        }

        return new InteractableResult { success = false };
    }

    public ClientConnection? GetPlayer(int player_id)
    {
        ClientComponent? comp = registry.GetComponent<ClientComponent>(player_id);
        return comp?.client;
    }

    public ItemScriptResult ExecuteItemScript(string scriptPath, string functionName, ItemScriptContext context)
    {
        LuaFunction? func = LoadOrGetScript(scriptPath, "items", functionName);
        if (func is null)
        {
            Console.Error.WriteLine($"[LUA ERROR] No '{functionName}' for item script: {scriptPath}");
            return new ItemScriptResult { success = false };
        }

        object[] result;
        try
        {
            result = func.Call(context);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[ScriptManager] Item script error: {e.Message}");
            return new ItemScriptResult { success = false };
        }

        if (result.Length > 0 && result[0] is LuaTable tbl)
        {
            ItemScriptResult res = new();
            res.success = TableGet(tbl, "success", true);
            res.cancelEquip = TableGet(tbl, "cancelEquip", false);
            res.cancelUnequip = TableGet(tbl, "cancelUnequip", false);
            res.cancelDrop = TableGet(tbl, "cancelDrop", false);
            res.message = TableGet(tbl, "message", "");
            res.roomMessage = TableGet(tbl, "roomMessage", "");
            return res;
        }

        return new ItemScriptResult { success = false };
    }

    private static T TableGet<T>(LuaTable tbl, string key, T def)
    {
        object? v = tbl[key];
        if (v is null) return def;
        try
        {
            if (v is T typed) return typed;
            return (T)Convert.ChangeType(v, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
        }
        catch
        {
            return def;
        }
    }

    public static JsonNode? LuaTableToJson(LuaTable table)
    {
        bool isArray = true;
        long expected = 1;
        foreach (KeyValuePair<object, object> kv in table)
        {
            if (kv.Key is not long keyInt || keyInt != expected)
            {
                isArray = false;
                break;
            }
            expected++;
        }
        if (isArray && expected > 1)
        {
            JsonArray array = new();
            foreach (KeyValuePair<object, object> kv in table)
            {
                array.Add(LuaObjectToJson(kv.Value));
            }
            return array;
        }
        JsonObject obj = new();
        foreach (KeyValuePair<object, object> kv in table)
        {
            obj[kv.Key.ToString() ?? ""] = LuaObjectToJson(kv.Value);
        }
        return obj;
    }

    private static JsonNode? LuaObjectToJson(object? value)
    {
        return value switch
        {
            null => null,
            LuaTable table => LuaTableToJson(table),
            bool b => JsonValue.Create(b),
            double d => JsonValue.Create(d),
            long l => JsonValue.Create(l),
            string s => JsonValue.Create(s),
            _ => null
        };
    }
}
