namespace MudServer.Commands;

public enum PermissionLevel : byte
{
    Guest = 0,
    Player = 10,
    Moderator = 50,
    Admin = 100
}

public sealed class CommandResult
{
    public bool success;
    public string message = "";

    public CommandResult()
    {
        success = false;
    }

    public CommandResult(bool s)
    {
        success = s;
    }

    public CommandResult(bool s, string m)
    {
        success = s;
        message = m;
    }

    public static CommandResult Success()
    {
        return new CommandResult(true);
    }

    public static CommandResult Success(string msg)
    {
        return new CommandResult(true, msg);
    }

    public static CommandResult Failure(string msg)
    {
        return new CommandResult(false, msg);
    }
}

public delegate CommandResult CommandHandler(ClientConnection client, List<string> parameters, GameContext ctx);

public sealed class CommandNode
{
    public Dictionary<string, CommandNode> children = new();
    public string fullPath = "";
    public CommandHandler? handler;
    public PermissionLevel minPermission;
    public List<string> aliases = new();
    public bool hasHandler = false;

    public CommandNode FindOrCreateChild(string word)
    {
        if (children.TryGetValue(word, out CommandNode? node))
        {
            return node;
        }

        node = new CommandNode();
        children[word] = node;
        return node;
    }

    public CommandNode? FindChild(string word)
    {
        return children.TryGetValue(word, out CommandNode? node) ? node : null;
    }
}

public sealed class CommandTrie
{
    public sealed class MatchResult
    {
        public CommandNode? node = null;
        public int matchedWords = 0;
        public List<string> remaining = new();
        public bool found = false;
    }

    private readonly CommandNode root_ = new();

    public void Insert(List<string> path, CommandHandler handler, PermissionLevel minPerm)
    {
        if (path.Count == 0) return;

        CommandNode current = root_;
        string fullPath = "";

        for (int i = 0; i < path.Count; ++i)
        {
            if (i > 0) fullPath += " ";
            fullPath += path[i];

            current = current.FindOrCreateChild(path[i]);
        }

        current.handler = handler;
        current.minPermission = minPerm;
        current.fullPath = fullPath;
        current.hasHandler = true;
    }

    public MatchResult Match(List<string> words)
    {
        MatchResult result = new();

        if (words.Count == 0)
        {
            return result;
        }

        CommandNode current = root_;
        int matched = 0;
        CommandNode? lastMatch = null;
        int lastMatchCount = 0;

        for (int i = 0; i < words.Count; ++i)
        {
            CommandNode? child = current.FindChild(words[i]);
            if (child is null)
            {
                break;
            }

            current = child;
            matched++;

            if (current.hasHandler)
            {
                lastMatch = current;
                lastMatchCount = matched;
            }
        }

        if (lastMatch is not null)
        {
            result.found = true;
            result.node = lastMatch;
            result.matchedWords = lastMatchCount;

            for (int i = lastMatchCount; i < words.Count; ++i)
            {
                result.remaining.Add(words[i]);
            }
        }

        return result;
    }

    public bool Has(List<string> path)
    {
        if (path.Count == 0) return false;

        CommandNode current = root_;

        foreach (string word in path)
        {
            CommandNode? child = current.FindChild(word);
            if (child is null) return false;
            current = child;
        }

        return current.hasHandler;
    }

    public void CollectAll(List<string> @out)
    {
        CollectAllRecursive(root_, @out);
    }

    private static void CollectAllRecursive(CommandNode node, List<string> @out)
    {
        if (node.hasHandler && node.fullPath.Length > 0)
        {
            @out.Add(node.fullPath);
        }

        foreach (KeyValuePair<string, CommandNode> pair in node.children)
        {
            CollectAllRecursive(pair.Value, @out);
        }
    }

    public void CollectByPermission(List<CommandNode> @out, PermissionLevel level)
    {
        CollectByPermissionRecursive(root_, @out, level);
    }

    private static void CollectByPermissionRecursive(CommandNode node, List<CommandNode> @out, PermissionLevel level)
    {
        if (node.hasHandler && node.minPermission <= level)
        {
            @out.Add(node);
        }

        foreach (KeyValuePair<string, CommandNode> pair in node.children)
        {
            CollectByPermissionRecursive(pair.Value, @out, level);
        }
    }
}
