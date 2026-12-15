using NLua;

namespace MudServer.Commands;

public static class AbilityCommandHandler
{
    public static void RegisterSkillVerbs(CommandRegistry registry, GameContext ctx)
    {
        SortedDictionary<string, int> skillsPerVerb = new();
        foreach (EntityID entity in ctx.registry!.view<SkillDefinitionComponent>())
        {
            SkillDefinitionComponent? definition = ctx.registry.GetComponent<SkillDefinitionComponent>(entity);
            if (definition is null || definition.verb.Length == 0) continue;
            skillsPerVerb.TryGetValue(definition.verb, out int n);
            skillsPerVerb[definition.verb] = n + 1;
        }

        int registered = 0;
        foreach (KeyValuePair<string, int> entry in skillsPerVerb)
        {
            string verb = entry.Key;
            if (registry.HasCommand(verb))
            {
                Console.Error.WriteLine($"[Commands] Skill verb '{verb}' is already a command and was not registered.");
                continue;
            }
            if (entry.Value > 1)
            {
                Console.Out.WriteLine($"[Commands] Skill verb '{verb}' is shared by {entry.Value} skills; the one the player knows is used.");
            }
            string verbCopy = verb;
            registry.Register(verb,
                (client, parameters, context) => HandleVerbCall(verbCopy, client, parameters, context),
                PermissionLevel.Player);
            ++registered;
        }

        Console.Out.WriteLine($"[Commands] Registered {registered} skill verb(s).");
    }

    private static CommandResult HandleVerbCall(string verb, ClientConnection client,
        List<string> parameters, GameContext ctx)
    {
        EntityID playerID = client.playerEntityID;
        SkillHolderComponent? skillHolder = ctx.registry!.GetComponent<SkillHolderComponent>(playerID);
        if (skillHolder is null)
        {
            return CommandResult.Failure("You don't know any skills.");
        }

        int skillID = skillHolder.Lookup(verb);
        if (skillID == -1)
        {
            return CommandResult.Failure("You don't know how to " + verb + ".");
        }

        KeyValuePair<List<string>, int> parsed = TargetingUtils.ParseTarget(parameters);
        List<string> targetTokens = parsed.Key;
        int targetIndex = parsed.Value;
        if (targetTokens.Count == 0)
        {
            return CommandResult.Failure("What do you want to " + verb + "?");
        }

        TargetingIntentComponent targetingIntent = new()
        {
            sourceID = playerID,
            verb = verb,
            targetName = TargetingUtils.TokensToString(targetTokens),
            targetIndex = targetIndex,
            queryTokens = targetTokens,
            skillID = skillID,
            promptExpireTime = 30.0f,
            elapsedTime = 0.0f
        };

        ctx.registry.RemoveComponent<TargetingIntentComponent>(playerID);
        ctx.registry.AddComponent(playerID, targetingIntent);
        return CommandResult.Success();
    }

    public static void RegisterAll(CommandRegistry registry)
    {
        registry.RegisterWithAliases("cast", HandleCastCall, new List<string> { "" }, PermissionLevel.Player);
    }

    private static CommandResult HandleCastCall(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        EntityID playerID = client.playerEntityID;

        LuaTable parsed = ctx.scripts!.ParseInvocation(playerID, parameters);
        string error = (string?)parsed["error"] ?? "";
        if (error.Length > 0)
        {
            return CommandResult.Failure(error);
        }
        string incantation = (string?)parsed["incantation"] ?? "";
        if (incantation.Length == 0)
        {
            return CommandResult.Failure("Cast what? Trace the symbols you mean to burn.");
        }
        int restIndex = TableGetInt(parsed, "rest_index", 2);

        List<string> targetParams = new();
        if (restIndex >= 1)
        {
            for (int i = restIndex - 1; i < parameters.Count; ++i)
            {
                targetParams.Add(parameters[i]);
            }
        }
        KeyValuePair<List<string>, int> parsedTarget = TargetingUtils.ParseTarget(targetParams);
        List<string> targetTokens = parsedTarget.Key;
        int targetIndex = parsedTarget.Value;

        TargetingIntentComponent targetingIntent = new()
        {
            sourceID = playerID,
            incantation = incantation,
            verb = "cast",
            targetName = TargetingUtils.TokensToString(targetTokens),
            targetIndex = targetIndex,
            queryTokens = targetTokens,
            promptExpireTime = 30.0f,
            elapsedTime = 0.0f
        };

        ctx.registry!.RemoveComponent<TargetingIntentComponent>(playerID);
        ctx.registry.AddComponent(playerID, targetingIntent);
        return CommandResult.Success();
    }

    private static int TableGetInt(LuaTable table, string key, int def)
    {
        object? v = table[key];
        if (v is null) return def;
        try
        {
            return Convert.ToInt32(Convert.ToDouble(v));
        }
        catch
        {
            return def;
        }
    }
}
