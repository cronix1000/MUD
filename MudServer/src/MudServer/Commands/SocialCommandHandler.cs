namespace MudServer.Commands;

public static class SocialCommandHandler
{
    private static string BuildMessage(List<string> parameters)
    {
        if (parameters.Count == 0) return "";

        string message = "";
        for (int i = 0; i < parameters.Count; ++i)
        {
            message += parameters[i];
            if (i < parameters.Count - 1) message += " ";
        }
        return message;
    }

    public static void RegisterAll(CommandRegistry registry)
    {
        // Social commands
        registry.RegisterWithAliases("say", HandleSay, new List<string> { "'" }, PermissionLevel.Player);
        registry.RegisterWithAliases("tell", HandleTell, new List<string> { "whisper", "msg" }, PermissionLevel.Player);
        registry.RegisterWithAliases("shout", HandleShout, new List<string> { "yell" }, PermissionLevel.Player);
        registry.RegisterWithAliases("emote", HandleEmote, new List<string> { ":" }, PermissionLevel.Player);
        registry.RegisterWithAliases("who", HandleWho, new List<string> { "list" }, PermissionLevel.Player);
    }

    private static CommandResult HandleSay(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Say what?");
        }

        string message = BuildMessage(parameters);
        EntityID playerID = client.playerEntityID;

        // Get player name
        NameComponent? nameComp = ctx.registry!.GetComponent<NameComponent>(playerID);
        if (nameComp is null)
        {
            return CommandResult.Failure("You have no name!");
        }

        // Get player's room
        PositionComponent? posComp = ctx.registry.GetComponent<PositionComponent>(playerID);
        if (posComp is null)
        {
            return CommandResult.Failure("You are nowhere!");
        }

        string fullMessage = nameComp.displayName + " says: \"" + message + "\"";

        // Broadcast to room (TODO: Implement proper broadcasting)
        client.QueueMessage("You say: \"" + message + "\"\r\n");

        return CommandResult.Success();
    }

    private static CommandResult HandleTell(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        if (parameters.Count < 2)
        {
            return CommandResult.Failure("Tell who what?");
        }

        string targetName = parameters[0];
        string message = BuildMessage(parameters.GetRange(1, parameters.Count - 1));

        // TODO: Implement player lookup and messaging
        return CommandResult.Failure("Tell command not yet fully implemented.");
    }

    private static CommandResult HandleShout(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Shout what?");
        }

        string message = BuildMessage(parameters);

        // TODO: Implement zone-wide broadcast
        client.QueueMessage("You shout: \"" + message + "\"\r\n");

        return CommandResult.Success();
    }

    private static CommandResult HandleEmote(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Emote what?");
        }

        string action = BuildMessage(parameters);
        EntityID playerID = client.playerEntityID;

        NameComponent? nameComp = ctx.registry!.GetComponent<NameComponent>(playerID);
        if (nameComp is null)
        {
            return CommandResult.Failure("You have no name!");
        }

        // TODO: Broadcast emote to room
        client.QueueMessage(nameComp.displayName + " " + action + "\r\n");

        return CommandResult.Success();
    }

    private static CommandResult HandleWho(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        // TODO: Count online players
        client.QueueMessage("Players online: [Not yet implemented]\r\n");
        return CommandResult.Success();
    }
}
