using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MudServer.Networking;

public sealed class Server
{
    private GameContext gameContext;
    private GameEngine? engine;
    private ThreadSafeQueue<ClientInput> inputQueue; // Change to reference

    private TcpListener? listener;
    private readonly Dictionary<int, ClientConnection> activeClients = new();
    private readonly object clientsLock = new();
    private int nextClientId = 0;

    public Server(GameContext context, GameEngine? engineRef, ThreadSafeQueue<ClientInput> inputqueue)
    {
        gameContext = context;
        engine = engineRef;
        inputQueue = inputqueue;
    }

    public bool Start(string port)
    {
        try
        {
            listener = new TcpListener(IPAddress.Any, int.Parse(port));
            listener.Start();
        }
        catch (Exception e)
        {
            Console.WriteLine($"Server start failed: {e.Message}");
            return false;
        }

        Console.Write("Server Started");
        return true;
    }

    public bool Stop()
    {
        listener?.Stop();
        listener = null;
        return true;
    }

    public ClientConnection? GetClient(int clientId)
    {
        lock (clientsLock)
        {
            return activeClients.TryGetValue(clientId, out ClientConnection? client) ? client : null;
        }
    }

    public async Task Run(CancellationToken token)
    {
        Console.Write("Running server....");
        try
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient newSocket = await listener!.AcceptTcpClientAsync(token);
                AcceptClient(newSocket, token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (SocketException)
        {
        }
        catch (ObjectDisposedException)
        {
        }

        ClientConnection[] remaining;
        lock (clientsLock)
        {
            remaining = activeClients.Values.ToArray();
        }
        foreach (ClientConnection client in remaining)
        {
            FlushOutbound(client);
        }
    }

    public bool AcceptClient(TcpClient newSocket, CancellationToken token)
    {
        ClientConnection newClient = new(newSocket);
        // Set a unique client ID (you can use the socket number or a counter)
        newClient.clientID = Interlocked.Increment(ref nextClientId);

        newClient.SetEngine(engine);
        inputQueue.Push(new ClientInput { clientID = newClient.clientID, kind = ClientInputKind.Connected, connection = newClient });

        // Offer GMCP. Real telnet clients (Mudlet etc.) reply IAC DO GMCP
        // and our Negotiation handler flips ClientComponent.hasGMCP = true.
        // Browser clients via the gateway ignore these bytes.
        // Use SendPacket (not QueueMessage) to bypass the outbound escape pass,
        // which would otherwise double every IAC byte and corrupt the frame.
        newClient.SendPacket(new OutboundPacket { data = Telnet.buildNegotiation(Telnet.WILL, Telnet.GMCP), escapeTelnet = false });
        newClient.SendPacket(new OutboundPacket { data = Telnet.buildNegotiation(Telnet.DO, Telnet.GMCP), escapeTelnet = false });

        lock (clientsLock)
        {
            activeClients[newClient.clientID] = newClient;
        }

        Console.WriteLine($"New client connected with ID: {newClient.clientID}");
        _ = Task.Run(() => ClientLoop(newClient, token));
        return true;
    }

    private async Task ClientLoop(ClientConnection client, CancellationToken token)
    {
        NetworkStream stream = client.tcpClient!.GetStream();
        CancellationTokenSource clientCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        Task writer = Task.Run(() => WriteLoop(client, clientCts, token));

        bool disconnected = false;
        byte[] buf = new byte[4096];
        try
        {
            while (!token.IsCancellationRequested && !client.needsCleanup)
            {
                int bytes = await stream.ReadAsync(buf.AsMemory(0, buf.Length), clientCts.Token);
                if (bytes <= 0)
                {
                    disconnected = true;
                    break;
                }

                // Process the input that was received
                foreach (ClientInput input in client.ProcessIncomingBytes(buf, bytes))
                {
                    inputQueue.Push(input);
                }
                foreach (string line in client.DrainCompleteLines())
                {
                    inputQueue.Push(new ClientInput { clientID = client.clientID, rawText = line, kind = ClientInputKind.Line });
                }
            }
        }
        catch (OperationCanceledException)
        {
            disconnected = !token.IsCancellationRequested;
        }
        catch (Exception)
        {
            disconnected = true;
        }

        // 3. Handle Disconnection
        if (disconnected || client.needsCleanup)
        {
            Console.WriteLine("Client Disconnected");
            inputQueue.Push(new ClientInput { clientID = client.clientID, kind = ClientInputKind.Disconnected });
            lock (clientsLock)
            {
                activeClients.Remove(client.clientID);
            }
        }

        try
        {
            await writer;
        }
        catch
        {
        }
    }

    private async Task WriteLoop(ClientConnection client, CancellationTokenSource clientCts, CancellationToken token)
    {
        NetworkStream stream = client.tcpClient!.GetStream();
        try
        {
            while (!token.IsCancellationRequested)
            {
                if (client.needsCleanup)
                {
                    clientCts.Cancel();
                    return;
                }

                if (client.outbound.TryPop(out OutboundPacket? pkt, 20))
                {
                    byte[] bytes = pkt.escapeTelnet ? Telnet.escapeText(pkt.data) : pkt.data;
                    lock (client.writeLock)
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush();
                    }
                }
            }
        }
        catch (Exception)
        {
            client.needsCleanup = true;
            clientCts.Cancel();
        }
    }

    private void FlushOutbound(ClientConnection client)
    {
        NetworkStream? stream = client.tcpClient?.GetStream();
        if (stream is null) return;
        while (client.outbound.TryPop(out OutboundPacket? pkt))
        {
            byte[] bytes = pkt.escapeTelnet ? Telnet.escapeText(pkt.data) : pkt.data;
            try
            {
                lock (client.writeLock)
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                }
            }
            catch
            {
                return;
            }
        }
    }
}
