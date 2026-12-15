using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MudServer.Networking;

public sealed class AdminRequest
{
    public int connId = 0;
    public long reqId = 0;
    public string command = "";
}

public sealed class AdminResponse
{
    public int connId = 0;
    public long reqId = 0;
    public bool ok = true;
    public string output = "";
}

public sealed class AdminConsole
{
    private const int MAX_LINE_BYTES = 64 * 1024;

    private sealed class ConnState
    {
        public TcpClient? client;
        public bool authenticated = false;
        public bool dead = false;
        public string inBuffer = "";
        public string outBuffer = "";
        public readonly object writeLock = new();
    }

    private TcpListener? listener_;
    private string password_ = "";
    private bool enabled_ = false;
    private int nextConnId_ = 1;
    private readonly SortedDictionary<int, ConnState> conns_ = new();
    private readonly object connsLock = new();
    private readonly ThreadSafeQueue<AdminRequest> requests_ = new();
    private readonly ThreadSafeQueue<AdminResponse> responses_ = new();

    public bool Start(string port, string password)
    {
        password_ = password;
        enabled_ = !string.IsNullOrEmpty(password_);
        if (!enabled_)
        {
            Console.Out.WriteLine("Admin console disabled (MUD_ADMIN_TOKEN not set)");
            return true;
        }

        try
        {
            listener_ = new TcpListener(IPAddress.Any, int.Parse(port));
            listener_.Start();
        }
        catch (Exception e)
        {
            Console.Out.WriteLine($"Admin console: bind/listen on port {port} failed: {e.Message}");
            enabled_ = false;
            return false;
        }

        Console.Out.WriteLine($"Admin console listening on port {port}");
        return true;
    }

    public async Task Run(CancellationToken token)
    {
        Task pump = Task.Run(() => ResponsePumpLoop(token));
        try
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient sock = await listener_!.AcceptTcpClientAsync(token);
                AcceptConnection(sock, token);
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

        DrainResponses();
        CloseAll();
        try
        {
            await pump;
        }
        catch
        {
        }
    }

    public void Stop()
    {
        listener_?.Stop();
        listener_ = null;
    }

    public void Respond(AdminResponse response)
    {
        responses_.Push(response);
    }

    public ThreadSafeQueue<AdminRequest> Requests()
    {
        return requests_;
    }

    public bool IsEnabled()
    {
        return enabled_;
    }

    private void AcceptConnection(TcpClient sock, CancellationToken token)
    {
        int connId = Interlocked.Increment(ref nextConnId_);
        ConnState conn = new() { client = sock };
        lock (connsLock)
        {
            conns_[connId] = conn;
        }
        QueueSend(conn, new JsonObject { ["ok"] = true, ["proto"] = "mud-admin", ["version"] = 1 }.ToJsonString() + "\n");
        _ = Task.Run(() => ReadLoop(connId, conn, token));
        _ = Task.Run(() => WriteLoop(connId, conn, token));
    }

    private async Task ReadLoop(int connId, ConnState conn, CancellationToken token)
    {
        byte[] buf = new byte[4096];
        try
        {
            NetworkStream stream = conn.client!.GetStream();
            while (!conn.dead && !token.IsCancellationRequested)
            {
                int bytes = await stream.ReadAsync(buf.AsMemory(0, buf.Length), token);
                if (bytes <= 0)
                {
                    conn.dead = true;
                    break;
                }
                conn.inBuffer += Encoding.UTF8.GetString(buf, 0, bytes);
                int pos;
                while ((pos = conn.inBuffer.IndexOf('\n')) >= 0)
                {
                    string line = conn.inBuffer[..pos];
                    conn.inBuffer = conn.inBuffer[(pos + 1)..];
                    if (line.Length > 0 && line[^1] == '\r') line = line[..^1];
                    if (line.Length > 0) HandleLine(conn, connId, line);
                    if (conn.dead) break;
                }
                if (conn.inBuffer.Length > MAX_LINE_BYTES)
                {
                    conn.dead = true;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            conn.dead = true;
        }

        if (conn.dead)
        {
            RemoveConn(connId);
        }
    }

    private async Task WriteLoop(int connId, ConnState conn, CancellationToken token)
    {
        try
        {
            NetworkStream stream = conn.client!.GetStream();
            while (!conn.dead && !token.IsCancellationRequested)
            {
                string? chunk = null;
                lock (conn.writeLock)
                {
                    if (conn.outBuffer.Length > 0)
                    {
                        chunk = conn.outBuffer;
                        conn.outBuffer = "";
                    }
                }
                if (chunk is null)
                {
                    await Task.Delay(50, token);
                    continue;
                }
                byte[] bytes = Encoding.UTF8.GetBytes(chunk);
                await stream.WriteAsync(bytes, token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            conn.dead = true;
        }

        if (conn.dead)
        {
            RemoveConn(connId);
        }
    }

    private void HandleLine(ConnState conn, int connId, string line)
    {
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(line);
        }
        catch
        {
            parsed = null;
        }
        if (parsed is not JsonObject parsedObj)
        {
            QueueSend(conn, new JsonObject { ["ok"] = false, ["error"] = "malformed request" }.ToJsonString() + "\n");
            return;
        }

        if (!conn.authenticated)
        {
            if (SafeJson.AsString(parsedObj["auth"]) == password_)
            {
                conn.authenticated = true;
                QueueSend(conn, new JsonObject { ["ok"] = true, ["authenticated"] = true }.ToJsonString() + "\n");
            }
            else
            {
                QueueSend(conn, new JsonObject { ["ok"] = false, ["error"] = "invalid token" }.ToJsonString() + "\n");
                conn.dead = true;
            }
            return;
        }

        AdminRequest req = new()
        {
            connId = connId,
            reqId = GetLong(parsedObj, "id"),
            command = SafeJson.AsString(parsedObj["cmd"]) ?? ""
        };
        if (req.command.Length == 0)
        {
            QueueSend(conn, new JsonObject { ["id"] = req.reqId, ["ok"] = true, ["output"] = "" }.ToJsonString() + "\n");
            return;
        }
        requests_.Push(req);
    }

    private static long GetLong(JsonObject o, string key)
    {
        if (o.TryGetValueSafe(key, out JsonNode? node) && node is not null)
        {
            try
            {
                return (long)SafeJson.CoerceDouble(node);
            }
            catch
            {
                return 0;
            }
        }
        return 0;
    }

    private void QueueSend(ConnState conn, string text)
    {
        lock (conn.writeLock)
        {
            if (conn.outBuffer.Length + text.Length > MAX_LINE_BYTES)
            {
                conn.dead = true;
                return;
            }
            conn.outBuffer += text;
        }
    }

    private async Task ResponsePumpLoop(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                DrainResponses();
                await Task.Delay(50, token);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void DrainResponses()
    {
        while (responses_.TryPop(out AdminResponse response))
        {
            ConnState? conn;
            lock (connsLock)
            {
                if (!conns_.TryGetValue(response.connId, out conn)) continue;
            }
            JsonObject body = new() { ["id"] = response.reqId, ["ok"] = response.ok, ["output"] = response.output };
            QueueSend(conn, body.ToJsonString() + "\n");
        }
    }

    private void RemoveConn(int connId)
    {
        ConnState? conn;
        lock (connsLock)
        {
            if (!conns_.Remove(connId, out conn)) return;
        }
        try
        {
            conn?.client?.Close();
        }
        catch
        {
        }
    }

    private void CloseAll()
    {
        List<ConnState> remaining;
        lock (connsLock)
        {
            remaining = conns_.Values.ToList();
            conns_.Clear();
        }
        foreach (ConnState conn in remaining)
        {
            try
            {
                if (conn.outBuffer.Length > 0)
                {
                    NetworkStream? stream = conn.client?.GetStream();
                    if (stream is not null)
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(conn.outBuffer);
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush();
                    }
                }
                conn.client?.Close();
            }
            catch
            {
            }
        }
    }
}
