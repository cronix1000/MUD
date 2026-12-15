namespace MudServer.Commands;

public static class DigCommandHandler
{
    private static readonly Dictionary<string, Direction> directionMap = new()
    {
        { "n", Direction.North }, { "north", Direction.North },
        { "s", Direction.South }, { "south", Direction.South },
        { "e", Direction.East },  { "east", Direction.East },
        { "w", Direction.West },  { "west", Direction.West },
        { "u", Direction.Up },    { "up", Direction.Up },
        { "d", Direction.Down },  { "down", Direction.Down }
    };

    private static int nextDigRoomId = 1000000;

    public static void RegisterAll(CommandRegistry registry)
    {
        registry.Register("dig", HandleDig, PermissionLevel.Player);
    }

    private static CommandResult HandleDig(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Dig in which direction?");
        }

        if (!directionMap.TryGetValue(parameters[0], out Direction direction))
        {
            return CommandResult.Failure("That's not a valid direction.");
        }

        // Gameplay gates (stone hardness, tool checks, resource costs) go here.

        PositionComponent? pos = ctx.registry!.GetComponent<PositionComponent>(client.playerEntityID);
        if (pos is null)
        {
            return CommandResult.Failure("You are nowhere.");
        }

        RoomIdentityComponent? currentIdentity = null;
        EntityID currentRoomEntity = 0;
        foreach (EntityID e in ctx.registry.view<RoomIdentityComponent>())
        {
            RoomIdentityComponent? identity = ctx.registry.GetComponent<RoomIdentityComponent>(e);
            if (identity is not null && identity.roomId == pos.roomId)
            {
                currentIdentity = identity;
                currentRoomEntity = e;
                break;
            }
        }
        if (currentIdentity is null)
        {
            return CommandResult.Failure("There is nothing here to dig through.");
        }

        RoomExitsComponent? currentExits = ctx.registry.GetComponent<RoomExitsComponent>(currentRoomEntity);
        if (currentExits is not null && currentExits.HasExit(direction))
        {
            return CommandResult.Failure("There is already a passage that way.");
        }

        Direction reverse = Direction.None;
        switch (direction)
        {
            case Direction.North: reverse = Direction.South; break;
            case Direction.South: reverse = Direction.North; break;
            case Direction.East: reverse = Direction.West; break;
            case Direction.West: reverse = Direction.East; break;
            case Direction.Up: reverse = Direction.Down; break;
            case Direction.Down: reverse = Direction.Up; break;
        }

        int newRoomId = nextDigRoomId++;

        JsonObject roomData = new()
        {
            ["id"] = newRoomId,
            ["name"] = "A freshly dug area",
            ["description"] = "A freshly dug area.",
            ["regionId"] = currentIdentity.regionId,
            ["zoneId"] = currentIdentity.zoneId,
            ["zoneName"] = currentIdentity.zoneName,
            ["spawn"] = new JsonObject { ["x"] = 0, ["y"] = 0 },
            ["exits"] = new JsonObject { [DirectionUtils.DirectionToString(reverse)] = currentIdentity.roomId }
        };

        if (ctx.worldManager is null || ctx.worldManager.world is null)
        {
            return CommandResult.Failure("The world is not ready.");
        }
        ctx.worldManager.world.GetRoomFactory(ctx).CreateRoom(roomData);

        RoomExit forwardExit = new();
        forwardExit.direction = direction;
        forwardExit.targetRoomId = newRoomId;
        if (currentExits is not null)
        {
            currentExits.exits[direction] = forwardExit;
        }
        else
        {
            RoomExitsComponent exits = new();
            exits.exits[direction] = forwardExit;
            ctx.registry.AddComponent(currentRoomEntity, exits);
        }

        string msg = "You dig " + DirectionUtils.DirectionToString(direction) + " into solid rock, opening a new chamber.";
        client.QueueMessage(msg + "\r\n");

        ctx.registry.AddComponent(client.playerEntityID, new MoveIntentComponent { direction = direction });
        return CommandResult.Success();
    }
}
