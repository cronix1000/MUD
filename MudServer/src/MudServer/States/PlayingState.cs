namespace MudServer.States;

public sealed class PlayingState : GameState
{
    public GameContext ctx;

    public PlayingState(GameContext context)
    {
        ctx = context;
    }

    public override void OnEnter(ClientConnection client)
    {
        // Commands are sent during login (in LoginState)
    }

    public override void HandleInput(ClientConnection client, List<string> p)
    {
        // Reconstruct input from vector
        string input = "";
        for (int i = 0; i < p.Count; ++i)
        {
            if (i > 0) input += " ";
            input += p[i];
        }

        // Use new command registry with chain support
        if (ctx.commandRegistry is not null)
        {
            ctx.commandRegistry.Execute(client, input);
        }
    }

    public override void HandleGMCP(ClientConnection client, string module, string jsonText)
    {
        if (module == Gmcp.Client_Subscriptions_List)
        {
            try
            {
                JsonNode? j = JsonNode.Parse(jsonText);
                if (j is JsonArray array)
                {
                    client.subscribedModules.Clear();
                    foreach (JsonNode? v in array)
                    {
                        string? s = SafeJson.AsString(v);
                        if (s is not null) client.subscribedModules.Add(s);
                    }
                }
            }
            catch
            {
                // Bad JSON; ignore.
            }
        }
        else if (module == Gmcp.Core_Goodbye)
        {
            client.DisconnectGracefully();
        }
        else if (module == Gmcp.Core_Hello || module == Gmcp.Core_Supports_Set)
        {
            // Informational; no action required.
        }
        // All other modules are server-initiated; clients don't send them.
    }
}
