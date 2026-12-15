namespace MudServer.Networking;

public enum ClientInputKind
{
    Line,
    Disconnected,
    Connected,
    Gmcp
}

public sealed class ClientInput
{
    public int clientID = -1;
    public string rawText = "";
    public ClientInputKind kind = ClientInputKind.Line;
    public ClientConnection? connection; // only set for Kind.Connected
    public string gmcpModule = "";
    public string gmcpJson = "";
}

public sealed class OutboundPacket
{
    public byte[] data = Array.Empty<byte>();
    public bool escapeTelnet;
}
