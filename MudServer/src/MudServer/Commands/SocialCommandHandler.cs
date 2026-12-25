namespace MudServer.Commands;

public static class SocialCommandHandler
{
    private static string BuildMessage(List<string> parameters)
    {
        if (parameters.Count == 0)
            return "";

        string message = "";
        for (int i = 0; i < parameters.Count; ++i)
        {
            message += parameters[i];
            if (i < parameters.Count - 1)
                message += " ";
        }
        return message;
    }

    public static void RegisterAll(CommandRegistry registry)
    {
        // Social commands
        registry.RegisterWithAliases(
            "say",
            HandleSay,
            new List<string> { "'" },
            PermissionLevel.Player
        );
        registry.RegisterWithAliases(
            "tell",
            HandleTell,
            new List<string> { "whisper", "msg" },
            PermissionLevel.Player
        );
        registry.RegisterWithAliases(
            "shout",
            HandleShout,
            new List<string> { "yell" },
            PermissionLevel.Player
        );
        registry.RegisterWithAliases(
            "emote",
            HandleEmote,
            new List<string> { ":" },
            PermissionLevel.Player
        );
        registry.RegisterWithAliases(
            "who",
            HandleWho,
            new List<string> { "list" },
            PermissionLevel.Player
        );
        registry.RegisterWithAliases(
            "invite",
            HandlePartyInvite,
            new List<string> { },
            PermissionLevel.Player
        );
    }

    public static CommandResult HandlePartyInvite(
        ClientConnection client,
        List<string> parameters,
        GameContext ctx
    )
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Invite Who?");
        }

        EntityID playerID = client.playerEntityID;
        string invitedPlayer = parameters[0];
        string finishedPlayerName = "";
        Dictionary<EntityID, string> potentialPlayers = ctx.entityFind.FindPlayersGlobally(
            invitedPlayer
        );
        EntityID invitedPlayerID;
        if (potentialPlayers.Count == 1)
        {
            invitedPlayerID = potentialPlayers.First().Key;
            finishedPlayerName = potentialPlayers.First().Value;
        }
        else if (potentialPlayers.Count == 0)
        {
            return CommandResult.Failure("Invite Who?");
        }
        else
        {
            string @out = "";
            @out += "Too many players to please type out the whole name of one";
            @out += "\r\n";
            foreach (KeyValuePair<EntityID, string> name in potentialPlayers)
            {
                @out += name.Value is not null ? name.Value : "(unknown)";
                @out += "\r\n";
            }
            return CommandResult.Failure(@out);
        }

        List<EntityID> partyCheck = ctx.registry!.view<PartyComponent>();

        foreach (EntityID partyID in partyCheck)
        {
            PartyComponent party = ctx.registry.GetComponent<PartyComponent>(partyID);

            if (party.partyLeader == playerID)
            {
                // invite to existing partyComponent
                // Get existing party
                PartyIntentComponent partyIntent = new PartyIntentComponent()
                {
                    partyIntent = PartyIntent.Invite,
                    invitedPlayers = new Dictionary<PartyInvited, EntityID>()
                    {
                        { PartyInvited.Member, invitedPlayerID },
                    },
                    existingPartyID = partyID,
                };
            }
            else if (party.partyMember.Contains(playerID))
            {
                // player is in party but not the Leader
                // #TODO party rules so a party leader can let players invite other players
                CommandResult.Failure("Only the leader of a party can invite a player");
            }
            else if (party.partyMember.Contains(invitedPlayerID))
            {
                // player invited is already in a party
                CommandResult.Failure("That player is already in a party");
            }
            else
            {
                // player invited is not in a party proceed
                PartyIntentComponent partyIntent = new PartyIntentComponent()
                {
                    partyIntent = PartyIntent.New,
                    invitedPlayers = new Dictionary<PartyInvited, EntityID>()
                    {
                        { PartyInvited.Leader, playerID },
                        { PartyInvited.Member, invitedPlayerID },
                    },
                };
            }
        }
        return CommandResult.Success("You've invited " + finishedPlayerName);
    }

    private static CommandResult HandleSay(
        ClientConnection client,
        List<string> parameters,
        GameContext ctx
    )
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Say what?");
        }

        string message = BuildMessage(parameters);
        EntityID playerID = client.playerEntityID;

        string invitedPlayer = parameters[0];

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
        PlayerSaidEventData ectx = new PlayerSaidEventData(playerID, posComp.roomId, fullMessage);
        ctx.eventBus!.Publish(EventType.PlayerSaid, new EventContext() { data = ectx });
        return CommandResult.Success();
    }

    private static CommandResult HandleTell(
        ClientConnection client,
        List<string> parameters,
        GameContext ctx
    )
    {
        if (parameters.Count < 2)
        {
            return CommandResult.Failure("Tell who what?");
        }

        EntityID playerID = client.playerEntityID;

        string invitedPlayer = parameters[0];
        string finishedPlayerName = "";
        Dictionary<EntityID, string> potentialPlayers = ctx.entityFind.FindPlayersGlobally(
            invitedPlayer
        );
        EntityID targetPlayerID;
        if (potentialPlayers.Count == 1)
        {
            targetPlayerID = potentialPlayers.First().Key;
            finishedPlayerName = potentialPlayers.First().Value;
        }
        else if (potentialPlayers.Count == 0)
        {
            return CommandResult.Failure("Who are you talking to?");
        }
        else
        {
            string @out = "";
            @out += "Too many players to please type out the whole name of one";
            @out += "\r\n";
            foreach (KeyValuePair<EntityID, string> name in potentialPlayers)
            {
                @out += name.Value is not null ? name.Value : "(unknown)";
                @out += "\r\n";
            }
            return CommandResult.Failure(@out);
        }

        string message = BuildMessage(parameters.GetRange(1, parameters.Count - 1));
        PlayerWhisperedEventData ectx = new PlayerWhisperedEventData(
            playerID,
            targetPlayerID,
            message
        );
        ctx.eventBus!.Publish(EventType.PlayerWhispered, new EventContext() { data = ectx });

        // TODO: Implement player lookup and messaging
        return CommandResult.Failure("Tell command not yet fully implemented.");
    }

    private static CommandResult HandleShout(
        ClientConnection client,
        List<string> parameters,
        GameContext ctx
    )
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Shout what?");
        }
        EntityID playerID = client.playerEntityID;
        string message = BuildMessage(parameters);
        PlayerShoutedEventData ectx = new PlayerShoutedEventData(playerID, message);
        ctx.eventBus!.Publish(EventType.PlayerShouted, new EventContext() { data = ectx });

        // TODO: Implement zone-wide broadcast
        client.QueueMessage("You shout: \"" + message + "\"\r\n");

        return CommandResult.Success();
    }

    private static CommandResult HandleEmote(
        ClientConnection client,
        List<string> parameters,
        GameContext ctx
    )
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
        PositionComponent? posComp = ctx.registry.GetComponent<PositionComponent>(playerID);
        if (posComp is null)
        {
            return CommandResult.Failure("You are nowhere!");
        }

        string fullMessage = nameComp.displayName + " " + EmoteLibrary(parameters[0]) + "\r\n"; // Broadcast to room (TODO: Implement proper broadcasting)
        PlayerSaidEventData ectx = new PlayerSaidEventData(playerID, posComp.roomId, fullMessage);
        ctx.eventBus!.Publish(EventType.PlayerSaid, new EventContext() { data = ectx });

        // TODO: Broadcast emote to room
        client.QueueMessage(nameComp.displayName + " " + action + "\r\n");

        return CommandResult.Success();
    }

    private static CommandResult HandleWho(
        ClientConnection client,
        List<string> parameters,
        GameContext ctx
    )
    {
        // TODO: Count online players
        client.QueueMessage("Players online: [Not yet implemented]\r\n");
        return CommandResult.Success();
    }

    private static string EmoteLibrary(string emote)
    {
        switch (emote)
        {
            case "tableflip":
                return "(╯°□°)╯︵ ┻━┻";

            default:
                return "No Emote";
        }
    }
}
