namespace MudServer.Commands;

public static class InteractCommandHandler
{
    public static void RegisterAll(CommandRegistry registry)
    {
        registry.RegisterWithAliases("interact", HandleInteract, new List<string> { "use" }, PermissionLevel.Player);
        registry.RegisterWithAliases("pray", HandlePray, new List<string>(), PermissionLevel.Player);
        registry.RegisterWithAliases("open", HandleOpen, new List<string>(), PermissionLevel.Player);
        //registry.RegisterWithAliases("enter", HandleEnter, {}, PermissionLevel.Player); // for portals if I choose to make them not on touch
    }

    private static CommandResult HandleInteract(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Interact with what?");
        }

        EntityID playerID = client.playerEntityID;
        PositionComponent? playerPos = ctx.registry!.GetComponent<PositionComponent>(playerID);
        if (playerPos is null)
        {
            return CommandResult.Failure("You are nowhere.");
        }

        return ResolveAndIntent(ctx, playerID, playerPos, parameters, "use");
    }

    private static CommandResult HandleOpen(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Open what?");
        }

        EntityID playerID = client.playerEntityID;
        PositionComponent? playerPos = ctx.registry!.GetComponent<PositionComponent>(playerID);
        if (playerPos is null)
        {
            return CommandResult.Failure("You are nowhere.");
        }

        return ResolveAndIntent(ctx, playerID, playerPos, parameters, "open");
    }

    private static CommandResult HandlePray(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Pray at what?");
        }

        EntityID playerID = client.playerEntityID;
        PositionComponent? playerPos = ctx.registry!.GetComponent<PositionComponent>(playerID);
        if (playerPos is null)
        {
            return CommandResult.Failure("You are nowhere.");
        }

        return ResolveAndIntent(ctx, playerID, playerPos, parameters, "pray");
    }

    private static CommandResult ResolveAndIntent(GameContext ctx,
        EntityID playerID, PositionComponent playerPos,
        List<string> parameters, string action)
    {
        bool Accepts(InteractableComponent inter)
        {
            if (action == "open") return inter.interaction_type == "door" || inter.interaction_type == "chest";
            if (action == "pray") return inter.interaction_type == "healing";
            return true;
        }

        foreach (EntityID e in ctx.entityFind!.FindInEquipment(playerID, parameters))
        {
            InteractableComponent? inter = ctx.registry!.GetComponent<InteractableComponent>(e);
            if (inter is not null && Accepts(inter))
            {
                ctx.registry.AddComponent(playerID, new InteractableIntentComponent { interactEntityId = e, action = action, parameters = "" });
                return CommandResult.Success();
            }
        }

        foreach (EntityID e in ctx.entityFind.FindByShape(
                playerPos.roomId, playerPos.x, playerPos.y,
                parameters, EntityResolver.ShapeAround()))
        {
            InteractableComponent? inter = ctx.registry!.GetComponent<InteractableComponent>(e);
            if (inter is null) continue;
            if (!Accepts(inter)) continue;
            ctx.registry.AddComponent(playerID, new InteractableIntentComponent { interactEntityId = e, action = action, parameters = "" });
            return CommandResult.Success();
        }

        return CommandResult.Failure("You don't see that here.");
    }
}
