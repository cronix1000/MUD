namespace MudServer.Commands;

public static class StopCommandHandler
{
    public static void RegisterAll(CommandRegistry registry)
    {
        registry.Register("stop", HandleStop, PermissionLevel.Player);
    }

    private static CommandResult HandleStop(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        EntityID playerID = client.playerEntityID;

        bool wasFighting = false;

        if (ctx.registry!.GetComponent<CombatIntentComponent>(playerID) is not null)
        {
            ctx.registry.RemoveComponent<CombatIntentComponent>(playerID);
            wasFighting = true;
        }

        if (ctx.registry.GetComponent<SkillWindupComponent>(playerID) is not null)
        {
            ctx.registry.RemoveComponent<SkillWindupComponent>(playerID);
            wasFighting = true;
        }

        return CommandResult.Success(wasFighting ? "You stop fighting." : "You aren't fighting.");
    }
}
