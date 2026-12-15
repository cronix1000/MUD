namespace MudServer.States;

public abstract class GameState
{
    // push a menu to the user
    public abstract void OnEnter(ClientConnection client);

    public virtual void OnResume(ClientConnection client)
    {
        OnEnter(client);
    }

    // handle progress & input in the menu
    public abstract void HandleInput(ClientConnection client, List<string> input);

    // Receive a parsed GMCP packet from the client. Default is a no-op;
    // states that care about GMCP (e.g. PlayingState) override this.
    public virtual void HandleGMCP(ClientConnection client, string module, string json)
    {
    }
}
