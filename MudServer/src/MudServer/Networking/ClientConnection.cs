using System.Net.Sockets;
using System.Text;

namespace MudServer.Networking;

public sealed class ClientConnection
{
    public bool hasGMCP;
    public HashSet<string> subscribedModules = new();
    public TcpClient? tcpClient;
    public int clientID;
    public int playerId = -1;
    public bool needsCleanup;
    public bool consoleAdmin;
    public int playerEntityID = -1;
    public ThreadSafeQueue<OutboundPacket> outbound = new();

    public readonly object writeLock = new();
    private int disconnectAnnounced;

    private NetworkStream? stream;
    private readonly Telnet.Decoder telnetDecoder = new();
    private readonly List<byte> inputBuffer = new();
    private readonly Stack<States.GameState> stateStack = new();
    private GameEngine? engine;

    public ClientConnection()
    {
        // Console pseudo-client (clientID -1, no socket).
    }

    public ClientConnection(TcpClient newClient)
    {
        tcpClient = newClient;
        stream = newClient.GetStream();
        needsCleanup = false;
        hasGMCP = false;
        consoleAdmin = false;
        playerEntityID = -1;
        playerId = -1;
    }

    public GameEngine? GetEngine()
    {
        return engine;
    }

    public bool isSubscribed(string module)
    {
        return subscribedModules.Count == 0 || subscribedModules.Contains(module);
    }

    public void SetEngine(GameEngine? _engine)
    {
        engine = _engine;
    }

    public bool IsSocketConnected()
    {
        return stream is not null;
    }

    public int Read(byte[] buffer)
    {
        return stream!.Read(buffer, 0, buffer.Length);
    }

    public bool TryAnnounceDisconnect()
    {
        return Interlocked.Exchange(ref disconnectAnnounced, 1) == 0;
    }

    public void DisconnectGracefully()
    {
        // 1. Send the TCP shutdown signal
        try
        {
            tcpClient?.Client.Shutdown(SocketShutdown.Send);
        }
        catch
        {
        }

        needsCleanup = true;
    }

    public List<string> DrainCompleteLines()
    {
        List<string> lines = new();
        int pos;
        while ((pos = inputBuffer.IndexOf((byte)'\n')) >= 0)
        {
            byte[] lineBytes = new byte[pos];
            inputBuffer.CopyTo(0, lineBytes, 0, pos);
            inputBuffer.RemoveRange(0, pos + 1);
            int end = lineBytes.Length;
            if (end > 0 && lineBytes[end - 1] == (byte)'\r') end--;
            string line = Encoding.UTF8.GetString(lineBytes, 0, end);
            if (line.Length > 0) lines.Add(line);
        }
        return lines;
    }

    public void QueueMessage(string msg)
    {
        if (msg.Length == 0)
        {
            return;
        }
        string line = msg;
        if (line[^1] != '\n')
        {
            line += "\r\n";
        }
        outbound.Push(new OutboundPacket { data = Encoding.UTF8.GetBytes(line), escapeTelnet = true });
    }

    public void QueueOutbound(OutboundPacket packet)
    {
        outbound.Push(packet);
    }

    public void SendPacket(OutboundPacket packet)
    {
        // Send the packet immediately (for GMCP and other protocol packets)
        if (stream is null) return;
        try
        {
            lock (writeLock)
            {
                stream.Write(packet.data, 0, packet.data.Length);
                stream.Flush();
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"SendPacket failed: {e.Message}");
            // Don't close socket here - let the main loop handle disconnection
        }
    }

    public void WriteBatch(byte[] bytes)
    {
        if (stream is null) return;
        lock (writeLock)
        {
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }
    }

    // Decodes raw socket bytes through the telnet codec. Text bytes accumulate
    // in the input buffer; GMCP subnegotiations become queued Gmcp inputs so the
    // game thread (not the network thread) dispatches them to the state stack.
    public List<ClientInput> ProcessIncomingBytes(byte[] data, int len)
    {
        List<ClientInput> inputs = new();
        foreach (Telnet.Decoded ev in telnetDecoder.feed(data.AsSpan(0, len)))
        {
            switch (ev.kind)
            {
                case Telnet.Event.TextByte:
                {
                    if (ev.data.Count > 0)
                    {
                        inputBuffer.Add(ev.data[0]);
                    }
                    break;
                }

                case Telnet.Event.Negotiation:
                {
                    if (ev.option == Telnet.GMCP)
                    {
                        hasGMCP = true;
                    }
                    break;
                }

                case Telnet.Event.SubnegStart:
                case Telnet.Event.SubnegData:
                    break;

                case Telnet.Event.SubnegEnd:
                {
                    if (ev.option == Telnet.GMCP)
                    {
                        string raw = Encoding.UTF8.GetString(ev.data.ToArray());
                        int sp = raw.IndexOf(' ');
                        if (sp >= 0)
                        {
                            inputs.Add(new ClientInput
                            {
                                clientID = clientID,
                                kind = ClientInputKind.Gmcp,
                                gmcpModule = raw[..sp],
                                gmcpJson = raw[(sp + 1)..],
                            });
                        }
                    }
                    break;
                }
            }
        }
        return inputs;
    }

    public void PushState(States.GameState state)
    {
        stateStack.Push(state);
        state.OnEnter(this);
    }

    public void PopState()
    {
        if (stateStack.Count == 0) return;

        stateStack.Pop();

        if (stateStack.Count > 0)
        {
            stateStack.Peek().OnResume(this);
        }
    }

    public States.GameState? TopState()
    {
        return stateStack.Count > 0 ? stateStack.Peek() : null;
    }

    public bool HasState()
    {
        return stateStack.Count > 0;
    }
}
