namespace MudServer.Commands;

public static class MovementCommandHandler
{
    public static void RegisterAll(CommandRegistry registry)
    {
        // Direction shortcuts
        registry.Register("north", HandleNorth, PermissionLevel.Player);
        registry.Register("south", HandleSouth, PermissionLevel.Player);
        registry.Register("east", HandleEast, PermissionLevel.Player);
        registry.Register("west", HandleWest, PermissionLevel.Player);
        registry.Register("up", HandleUp, PermissionLevel.Player);
        registry.Register("down", HandleDown, PermissionLevel.Player);

        // Full move command with direction parameter
        registry.Register("move", HandleMove, PermissionLevel.Player);
        registry.Register("climb", HandleClimb, PermissionLevel.Player);
    }

    private static CommandResult HandleMove(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        Dictionary<string, Direction> directionMap = new()
        {
            { "north", Direction.North },
            { "south", Direction.South },
            { "east", Direction.East },
            { "west", Direction.West },
            { "up", Direction.Up },
            { "down", Direction.Down }
        };

        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Move in which direction?");
        }

        Direction direction = Direction.None;
        if (directionMap.TryGetValue(parameters[0], out Direction mapped))
        {
            direction = mapped;
        }

        if (direction != Direction.None)
        {
            ctx.registry!.AddComponent(client.playerEntityID, new MoveIntentComponent { direction = direction });
            return CommandResult.Success();
        }
        else
        {
            return CommandResult.Failure("That's not a valid direction.");
        }
    }

    private static CommandResult HandleNorth(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        ctx.registry!.AddComponent(client.playerEntityID, new MoveIntentComponent { direction = Direction.North });
        return CommandResult.Success();
    }

    private static CommandResult HandleSouth(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        ctx.registry!.AddComponent(client.playerEntityID, new MoveIntentComponent { direction = Direction.South });
        return CommandResult.Success();
    }

    private static CommandResult HandleEast(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        ctx.registry!.AddComponent(client.playerEntityID, new MoveIntentComponent { direction = Direction.East });
        return CommandResult.Success();
    }

    private static CommandResult HandleWest(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        ctx.registry!.AddComponent(client.playerEntityID, new MoveIntentComponent { direction = Direction.West });
        return CommandResult.Success();
    }

    private static CommandResult HandleUp(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        ctx.registry!.AddComponent(client.playerEntityID, new MoveIntentComponent { direction = Direction.Up });
        return CommandResult.Success();
    }

    private static CommandResult HandleDown(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        ctx.registry!.AddComponent(client.playerEntityID, new MoveIntentComponent { direction = Direction.Down });
        return CommandResult.Success();
    }

    private static CommandResult HandleClimb(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        // Climb defaults to up direction
        ctx.registry!.AddComponent(client.playerEntityID, new MoveIntentComponent { direction = Direction.Up });
        return CommandResult.Success();
    }
}
