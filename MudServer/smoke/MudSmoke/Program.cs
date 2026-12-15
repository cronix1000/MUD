using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using MudServer.Networking;

namespace MudSmoke;

public sealed class Bot : IDisposable
{
    private readonly TcpClient tcp;
    private readonly NetworkStream stream;
    private readonly Telnet.Decoder decoder = new();
    private readonly ConcurrentQueue<string> lines = new();
    private readonly Thread readThread;
    private readonly List<byte> pending = new();
    private readonly object pendingLock = new();
    private volatile bool closed;

    public List<string> Transcript { get; } = new();
    public bool LoginOk { get; private set; }
    public bool NeedsCreate { get; private set; }

    public Bot(string host, int port)
    {
        tcp = new TcpClient();
        tcp.Connect(host, port);
        stream = tcp.GetStream();
        stream.Write([0xFF, 0xFD, (byte)Telnet.GMCP]);
        stream.Write([0xFF, 0xFB, (byte)Telnet.GMCP]);
        stream.Flush();
        readThread = new Thread(ReadLoop) { IsBackground = true };
        readThread.Start();
    }

    public void Dispose()
    {
        closed = true;
        try { tcp.Close(); } catch { }
        readThread.Join(1000);
    }

    private void ReadLoop()
    {
        byte[] buffer = new byte[4096];
        try
        {
            while (!closed)
            {
                int read = stream.Read(buffer, 0, buffer.Length);
                if (read <= 0) break;

                lock (pendingLock)
                {
                    foreach (Telnet.Decoded ev in decoder.feed(buffer.AsSpan(0, read)))
                    {
                        if (ev.kind == Telnet.Event.TextByte)
                        {
                            pending.AddRange(ev.data);
                        }
                        else if (ev.kind == Telnet.Event.SubnegEnd && ev.option == Telnet.GMCP)
                        {
                            string gmcp = Encoding.UTF8.GetString(ev.data.ToArray());
                            Transcript.Add("[G] " + gmcp);
                        }
                    }
                    SplitPendingLines();
                }
            }
        }
        catch
        {
            closed = true;
        }
    }

    private void SplitPendingLines()
    {
        int newline = pending.IndexOf((byte)'\n');
        while (newline >= 0)
        {
            byte[] lineBytes = new byte[newline];
            pending.CopyTo(0, lineBytes, 0, newline);
            pending.RemoveRange(0, newline + 1);
            int end = lineBytes.Length;
            if (end > 0 && lineBytes[end - 1] == (byte)'\r') end--;
            string line = Encoding.UTF8.GetString(lineBytes, 0, end);
            lines.Enqueue(line);
            Transcript.Add("[S] " + line);
            newline = pending.IndexOf((byte)'\n');
        }
    }

    public void Send(string line)
    {
        Transcript.Add("[C] " + line);
        stream.Write(Encoding.UTF8.GetBytes(line + "\r\n"));
        stream.Flush();
    }

    public bool WaitFor(string marker, int timeoutMs)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (TryConsumeLine(line => line.Contains(marker, StringComparison.Ordinal)))
            {
                return true;
            }
            if (closed) return false;
            Thread.Sleep(10);
        }
        return false;
    }

    public string? WaitForAny(string[] markers, int timeoutMs)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            string? found = null;
            if (TryConsumeLine(line =>
            {
                foreach (string marker in markers)
                {
                    if (line.Contains(marker, StringComparison.Ordinal))
                    {
                        found = line;
                        return true;
                    }
                }
                return false;
            }))
            {
                return found;
            }
            if (closed) return null;
            Thread.Sleep(10);
        }
        return null;
    }

    private bool TryConsumeLine(Func<string, bool> predicate)
    {
        while (lines.TryDequeue(out string? line))
        {
            if (predicate(line))
            {
                return true;
            }
        }
        return false;
    }

    public List<string> Collect(int ms)
    {
        DateTime deadline = DateTime.UtcNow.AddMilliseconds(ms);
        List<string> received = new();
        while (DateTime.UtcNow < deadline)
        {
            while (lines.TryDequeue(out string? line))
            {
                received.Add(line);
            }
            Thread.Sleep(20);
        }
        return received;
    }

    public bool WaitForMenu()
    {
        return WaitFor("ENTERING MAIN MENU", 5000);
    }

    public void Login(string user, string pass)
    {
        Send("login");
        if (!WaitFor("Enter your username:", 3000)) return;
        Send(user);
        string? mid = WaitForAny(["Enter your password:", "User not found."], 3000);
        if (mid is null) return;
        if (mid.Contains("User not found.", StringComparison.Ordinal))
        {
            NeedsCreate = true;
            return;
        }
        Send(pass);

        string? outcome = WaitForAny(
            ["Login Successful! Entering world...", "User not found.", "Incorrect password.", "Login Failed (DB error)."],
            8000);
        if (outcome is null) return;
        if (outcome.Contains("User not found.", StringComparison.Ordinal))
        {
            NeedsCreate = true;
            return;
        }
        if (outcome.Contains("Login Successful! Entering world...", StringComparison.Ordinal))
        {
            LoginOk = true;
        }
    }

    public void CreateThenLogin(string user, string pass)
    {
        Send("create");
        if (!WaitFor("Enter your desired username:", 3000)) return;
        Send(user);
        if (!WaitFor("Choose a password (min 4 characters):", 3000)) return;
        Send(pass);
        if (!WaitFor("Confirm your password:", 3000)) return;
        Send(pass);
        if (!WaitFor("Character created successfully!", 8000)) return;

        WaitFor("Enter your username:", 3000);
        Login(user, pass);
    }

    public void RunCommands(IEnumerable<string> commands)
    {
        Collect(1000);
        foreach (string command in commands)
        {
            Send(command);
            Collect(700);
        }
    }

    public void PrintTranscript()
    {
        Console.WriteLine("--- transcript ---");
        foreach (string line in Transcript)
        {
            Console.WriteLine(line);
        }
    }
}

public static class Program
{
    public static int Main(string[] args)
    {
        string host = "127.0.0.1";
        string user = "smoketest";
        string pass = "smoketest";
        string? portArg = null;
        List<string> commands = new();
        List<string> positional = new();

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--host": host = args[++i]; break;
                case "--port": portArg = args[++i]; break;
                case "--user": user = args[++i]; break;
                case "--pass": pass = args[++i]; break;
                default: positional.Add(args[i]); break;
            }
        }
        commands.AddRange(positional.Count > 0 ? positional : ["north", "look", "inventory", "equip", "attack"]);

        int port = 27015;
        if (portArg is null)
        {
            string? envPort = Environment.GetEnvironmentVariable("MUD_GAME_PORT");
            if (envPort is not null && int.TryParse(envPort, out int parsed)) port = parsed;
        }
        else if (!int.TryParse(portArg, out port))
        {
            Console.Error.WriteLine($"bad --port '{portArg}'");
            return 1;
        }

        try
        {
            using Bot bot = new(host, port);
            if (!bot.WaitForMenu())
            {
                Console.Error.WriteLine($"FAIL: no main-menu banner from {host}:{port}");
                bot.PrintTranscript();
                return 1;
            }

            bot.Login(user, pass);
            if (bot.NeedsCreate)
            {
                Console.WriteLine("account missing; retrying via character creation");
                bot.Dispose();
                using Bot fresh = new(host, port);
                if (!fresh.WaitForMenu())
                {
                    Console.Error.WriteLine("FAIL: no main-menu banner on retry");
                    fresh.PrintTranscript();
                    return 1;
                }
                fresh.CreateThenLogin(user, pass);
                if (!fresh.LoginOk)
                {
                    Console.Error.WriteLine("FAIL: login after creation");
                    fresh.PrintTranscript();
                    return 1;
                }
                fresh.RunCommands(commands);
                fresh.PrintTranscript();
                return 0;
            }

            if (!bot.LoginOk)
            {
                Console.Error.WriteLine("FAIL: login");
                bot.PrintTranscript();
                return 1;
            }

            bot.RunCommands(commands);
            bot.PrintTranscript();
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
