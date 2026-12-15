namespace MudServer.Commands;

public sealed class CommandRegistry
{
    private static List<string> SplitCommandPath(string commandPath)
    {
        List<string> path = new();
        foreach (string word in commandPath.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            path.Add(TextHelperFunctions.ToLower(word));
        }
        return path;
    }

    private GameContext ctx_;
    private CommandTrie trie_ = new();

    public CommandRegistry(GameContext ctx)
    {
        ctx_ = ctx;
    }

    public void Register(string commandPath, CommandHandler handler, PermissionLevel minPerm)
    {
        List<string> path = SplitCommandPath(commandPath);

        if (path.Count > 0)
        {
            trie_.Insert(path, handler, minPerm);
        }
    }

    public bool HasCommand(string commandPath)
    {
        return trie_.Has(SplitCommandPath(commandPath));
    }

    public void RegisterWithAliases(string primaryPath, CommandHandler handler, List<string> aliases, PermissionLevel minPerm)
    {
        Register(primaryPath, handler, minPerm);

        foreach (string alias in aliases)
        {
            Register(alias, handler, minPerm);
        }
    }

    public void Execute(ClientConnection? client, string input)
    {
        if (client is null) return;

        List<List<string>> commands = CommandChain.Parse(input);

        foreach (List<string> cmdWords in commands)
        {
            if (cmdWords.Count == 0) continue;

            bool shouldContinue = ExecuteSingle(client, cmdWords);

            if (!shouldContinue)
            {
                // Chain stopped
                break;
            }
        }

        PromptTicker.SendPrompt(client, ctx_.registry?.GetComponent<StatComponent>(client.playerEntityID));
    }

    public bool ExecuteSingle(ClientConnection client, List<string> words)
    {
        if (words.Count == 0) return true;

        CommandTrie.MatchResult match = trie_.Match(words);

        if (!match.found || match.node is null)
        {
            client.QueueMessage("I don't understand that command.\r\n");
            return false; // Stop chain
        }

        // Check permission
        PermissionLevel playerPerm = client.consoleAdmin
            ? PermissionLevel.Admin
            : GetPlayerPermission(client.playerEntityID);
        if (playerPerm < match.node.minPermission)
        {
            client.QueueMessage("You don't have permission to use that command.\r\n");
            return false;
        }

        // Execute handler
        CommandResult result = match.node.handler!(client, match.remaining, ctx_);

        if (result.message.Length > 0)
        {
            client.QueueMessage(TextHelperFunctions.Colorize(result.message) + "\r\n");
        }

        return result.success; // Return whether to continue chain
    }

    public void SendCommandList(ClientConnection? client)
    {
        if (client is null) return;

        PermissionLevel playerPerm = GetPlayerPermission(client.playerEntityID);

        // Collect all commands at or below player's permission
        List<CommandNode> commands = new();
        trie_.CollectByPermission(commands, playerPerm);

        // Build JSON
        JsonArray cmdList = new();
        foreach (CommandNode node in commands)
        {
            cmdList.Add(BuildCommandJson(node));
        }

        JsonObject response = new();
        response["type"] = "command_list";
        response["commands"] = cmdList;

        client.QueueMessage(response.ToJsonString() + "\n");
    }

    public JsonArray GetCommandListJson(PermissionLevel level)
    {
        // Collect all commands at or below player's permission
        List<CommandNode> commands = new();
        trie_.CollectByPermission(commands, level);

        // Build JSON
        JsonArray cmdList = new();
        foreach (CommandNode node in commands)
        {
            cmdList.Add(BuildCommandJson(node));
        }

        return cmdList;
    }

    public bool HasPermission(EntityID playerId, PermissionLevel required)
    {
        PermissionLevel playerPerm = GetPlayerPermission(playerId);
        return playerPerm >= required;
    }

    public PermissionLevel GetPlayerPermission(EntityID playerId)
    {
        PermissionComponent? permComp = ctx_.registry?.GetComponent<PermissionComponent>(playerId);
        if (permComp is not null)
        {
            return (PermissionLevel)permComp.level;
        }
        return PermissionLevel.Guest;
    }

    private JsonObject BuildCommandJson(CommandNode node)
    {
        JsonObject cmd = new();
        cmd["name"] = node.fullPath;
        cmd["description"] = ""; // Could be added to CommandNode
        cmd["permission"] = (int)node.minPermission;

        if (node.aliases.Count > 0)
        {
            JsonArray aliases = new();
            foreach (string alias in node.aliases)
            {
                aliases.Add(alias);
            }
            cmd["aliases"] = aliases;
        }

        return cmd;
    }
}
