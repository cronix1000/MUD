namespace MudServer.Commands;

public static class CombatCommandHandler
{
    public static void RegisterAll(CommandRegistry registry)
    {
        registry.RegisterWithAliases("attack", HandleAttack, new List<string> { "kill", "a" }, PermissionLevel.Player);
    }

    private static CommandResult HandleAttack(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Attack who?");
        }

        EntityID playerID = client.playerEntityID;
        KeyValuePair<List<string>, int> parsed = TargetingUtils.ParseTarget(parameters);
        List<string> targetTokens = parsed.Key;
        int targetIndex = parsed.Value;
        if (targetTokens.Count == 0)
        {
            return CommandResult.Failure("Attack who?");
        }

        TargetingIntentComponent targetingIntent = new()
        {
            sourceID = playerID,
            targetName = TargetingUtils.TokensToString(targetTokens),
            targetIndex = targetIndex,
            queryTokens = targetTokens,
            skillID = -1,
            promptExpireTime = 30.0f,
            elapsedTime = 0.0f
        };

        ctx.registry!.RemoveComponent<TargetingIntentComponent>(playerID);
        ctx.registry.AddComponent(playerID, targetingIntent);
        return CommandResult.Success();
    }
}
