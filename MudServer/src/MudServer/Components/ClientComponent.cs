namespace MudServer.Components;

// Rich message structure that supports both terminal and web clients
public sealed class GameMessage
{
    public string type = "";
    public string consoleText = "";
    public string jsonData = "{}";

    public GameMessage()
    {
    }

    public GameMessage(string msgType, string text, string data = "{}")
    {
        type = msgType;
        consoleText = text;
        jsonData = data;
    }
}

public sealed class ClientComponent
{
    public Networking.ClientConnection? client;

    public List<GameMessage> messageQueue = new();

    public bool isWebClient = false;
    public bool hasGMCP = false;
    public bool hasSideBar = false;
    public bool hasMiniMap = false;

    public void QueueGameMessage(GameMessage msg)
    {
        messageQueue.Add(msg);
    }

    public void QueueGameMessage(string type, string consoleText, string jsonData = "{}")
    {
        messageQueue.Add(new GameMessage(type, consoleText, jsonData));
    }

    public bool HasPendingMessages()
    {
        return messageQueue.Count > 0;
    }

    public void ClearMessageQueue()
    {
        messageQueue.Clear();
    }

    public void SetCapabilities(bool web, bool gmcp, bool sidebar, bool minimap)
    {
        isWebClient = web;
        hasGMCP = gmcp;
        hasSideBar = sidebar;
        hasMiniMap = minimap;
    }
}
