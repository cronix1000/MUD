using System.Text;

namespace MudServer.Core;

internal static class Program
{
    private const string DEFAULT_PORT = "27015";

    // Separate queue for console commands
    private static readonly ThreadSafeQueue<string> consoleQueue = new();
    private static volatile bool consoleRunning = true;

    private static void ConsoleInputThread()
    {
        Console.Out.WriteLine("Server console ready. Type 'help' for commands or 'quit' to shutdown.");

        while (consoleRunning)
        {
            Console.Out.Write("> ");
            string? line = Console.ReadLine();
            if (line is null)
            {
                if (consoleRunning && !OperatingSystem.IsWindows() && !Console.IsInputRedirected)
                {
                    consoleQueue.Push("quit");
                }
                break;
            }

            if (line.Length > 0)
            {
                consoleQueue.Push(line);
            }
        }
    }

    private static void ProcessConsoleCommand(string command, GameEngine engine, GameContext ctx, Server server)
    {
        if (command == "quit" || command == "shutdown" || command == "exit")
        {
            Console.Out.WriteLine("Shutting down server...");
            consoleRunning = false;
            engine.Quit();
        }
        else if (command == "help")
        {
            Console.Out.WriteLine("Available commands:");
            Console.Out.WriteLine("  quit/shutdown/exit - Stop the server gracefully");
            Console.Out.WriteLine("  status            - Show server status");
            Console.Out.WriteLine("  players           - List connected players");
            Console.Out.WriteLine("  save              - Force save all data");
            Console.Out.WriteLine("  help              - Show this help message");
        }
        else if (command == "status")
        {
            Console.Out.WriteLine("Server is running.");
            Console.Out.WriteLine($"Console queue size: {consoleQueue.Size()}");
        }
        else if (command == "players")
        {
            Console.Out.WriteLine("Connected players: (feature to be implemented)");
        }
        else if (command == "save")
        {
            Console.Out.WriteLine("Saving all data...");
        }
        else
        {
            Console.Out.WriteLine($"Unknown command: {command}");
            Console.Out.WriteLine("Type 'help' for available commands.");
        }
    }

    private static string CollectConsoleOutput(ClientConnection console)
    {
        string output = "";
        while (console.outbound.TryPop(out OutboundPacket? pkt))
        {
            output += Encoding.UTF8.GetString(pkt.data);
        }
        return output;
    }

    private static string ToLower(string text)
    {
        return TextHelperFunctions.ToLower(text);
    }

    private static int FindPlayerEntityByName(GameEngine engine, GameContext ctx, string name)
    {
        string wanted = ToLower(name);
        foreach (KeyValuePair<int, ClientConnection> pair in engine.sessions)
        {
            if (pair.Value.playerEntityID < 0) continue;
            NameComponent? nameComp = ctx.registry!.GetComponent<NameComponent>(pair.Value.playerEntityID);
            if (nameComp is not null && ToLower(nameComp.displayName) == wanted)
            {
                return pair.Value.playerEntityID;
            }
        }
        return -1;
    }

    private static string JoinWords(List<string> words, int from)
    {
        string joined = "";
        for (int i = from; i < words.Count; ++i)
        {
            if (i > from) joined += " ";
            joined += words[i];
        }
        return joined;
    }

    private static List<string> SplitWords(string text)
    {
        List<string> words = new();
        foreach (string word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            words.Add(word);
        }
        return words;
    }

    private static void ProcessAdminCommand(AdminRequest req, AdminConsole adminConsole, GameEngine engine,
                                            GameContext ctx, ClientConnection console, long startMs)
    {
        string command = req.command;
        string output;
        bool ok = true;

        if (command == "help")
        {
            output =
                "Server verbs:\n" +
                "  status                  - uptime, sessions, queues\n" +
                "  players                 - list online players\n" +
                "  save                    - force-save all players\n" +
                "  broadcast <msg>         - message every online player\n" +
                "  as <player> <command>   - run a command as an online player\n" +
                "  restart                 - save + exit; the container comes back up\n" +
                "  shutdown                - save + exit\n" +
                "  help                    - this text\n" +
                "Anything else runs as a registered game command with Admin permission\n" +
                "(use 'as <player> ...' for commands that need a player context).";
        }
        else if (command == "status")
        {
            long upMs = Environment.TickCount64 - startMs;
            string worldLine = ctx.worldVersion > 0
                ? $"world version: v{ctx.worldVersion}" + (ctx.worldNote.Length > 0 ? $" ({ctx.worldNote})" : "")
                : "world version: (unreleased)";
            output = $"uptime: {upMs / 86400000}d {(upMs / 3600000) % 24}h {(upMs / 60000) % 60}m {(upMs / 1000) % 60}s\n" +
                     $"sessions: {engine.sessions.Count}\n" +
                     $"input queue: {engine.inputQueue.Size()}\n" +
                     $"game time: {(double)engine.time:F1}\n" +
                     worldLine;
        }
        else if (command == "players")
        {
            int count = 0;
            output = "Online players:";
            foreach (KeyValuePair<int, ClientConnection> pair in engine.sessions)
            {
                if (pair.Value.playerEntityID < 0) continue;
                NameComponent? nameComp = ctx.registry!.GetComponent<NameComponent>(pair.Value.playerEntityID);
                PermissionComponent? permComp = ctx.registry.GetComponent<PermissionComponent>(pair.Value.playerEntityID);
                output += "\n  " + (nameComp is not null ? nameComp.displayName : "(unnamed)")
                    + "  entity=" + pair.Value.playerEntityID
                    + "  perm=" + (permComp is not null ? permComp.level : 0);
                count++;
            }
            if (count == 0) output += "\n  (none)";
        }
        else if (command == "save")
        {
            engine.SaveAllPlayers();
            output = "Saved all players.";
        }
        else if (command == "broadcast" || command.StartsWith("broadcast ", StringComparison.Ordinal))
        {
            string message = command.Length > 10 ? command[10..] : "";
            if (message.Length == 0)
            {
                ok = false;
                output = "Usage: broadcast <message>";
            }
            else
            {
                string line = "*** " + message + "\r\n";
                int count = 0;
                foreach (KeyValuePair<int, ClientConnection> pair in engine.sessions)
                {
                    if (pair.Value.playerEntityID < 0) continue;
                    pair.Value.QueueMessage(line);
                    count++;
                }
                output = "Broadcast sent to " + count + " player(s).";
            }
        }
        else if (command.StartsWith("as ", StringComparison.Ordinal))
        {
            List<string> words = SplitWords(command);
            if (words.Count < 3)
            {
                ok = false;
                output = "Usage: as <player> <command>";
            }
            else
            {
                int entity = FindPlayerEntityByName(engine, ctx, words[1]);
                if (entity < 0)
                {
                    ok = false;
                    output = "No online player named '" + words[1] + "'.";
                }
                else
                {
                    string rest = JoinWords(words, 2);
                    int previous = console.playerEntityID;
                    console.playerEntityID = entity;
                    ctx.commandRegistry!.Execute(console, rest);
                    console.playerEntityID = previous;
                    output = CollectConsoleOutput(console);
                }
            }
        }
        else if (command == "restart")
        {
            output = "Saving players and exiting. The server will be brought back up automatically.";
            adminConsole.Respond(new AdminResponse { connId = req.connId, reqId = req.reqId, ok = ok, output = output });
            engine.Quit();
            return;
        }
        else if (command == "shutdown" || command == "quit" || command == "exit")
        {
            output = "Saving players and shutting down. (Under Docker the restart policy brings it back up.)";
            adminConsole.Respond(new AdminResponse { connId = req.connId, reqId = req.reqId, ok = ok, output = output });
            engine.Quit();
            return;
        }
        else
        {
            ctx.commandRegistry!.Execute(console, command);
            output = CollectConsoleOutput(console);
            if (output.Length == 0) output = "(no output)";
        }

        adminConsole.Respond(new AdminResponse { connId = req.connId, reqId = req.reqId, ok = ok, output = output });
    }

    private static async Task<int> Main()
    {
        GameContext ctx = new();
        ThreadSafeQueue<ClientInput> inputQueue = new();
        GameEngine engine = new(ctx, inputQueue);
        Server server = new(ctx, engine, inputQueue);

        string gamePort = Environment.GetEnvironmentVariable("MUD_GAME_PORT") ?? DEFAULT_PORT;
        if (!server.Start(gamePort))
        {
            return 1;
        }

        AdminConsole adminConsole = new();
        string? adminToken = Environment.GetEnvironmentVariable("MUD_ADMIN_TOKEN");
        string? adminPort = Environment.GetEnvironmentVariable("MUD_ADMIN_PORT");
        if (!adminConsole.Start(adminPort ?? "27016", adminToken ?? ""))
        {
            server.Stop();
            return 1;
        }

        // Start network thread
        CancellationTokenSource netCts = new();
        Task networkTask = Task.Run(() => server.Run(netCts.Token));

        CancellationTokenSource adminCts = new();
        Task adminTask = Task.Run(() => adminConsole.Run(adminCts.Token));

        ClientConnection consoleClient = new() { consoleAdmin = true, clientID = -1 };
        consoleClient.SetEngine(engine);
        long startMs = Environment.TickCount64;

        // Start console input thread only when stdin is a TTY (interactive).
        // In detached/backgrounded contexts (CI, docker compose up -d without -t,
        // systemd, etc.) stdin is a closed pipe, and reading EOF would push "quit"
        // and shut the server down within seconds.
        if (OperatingSystem.IsWindows() || !Console.IsInputRedirected)
        {
            // Windows: spawn console thread unconditionally; user can close the console window to shut down.
            Thread consoleThread = new(ConsoleInputThread);
            consoleThread.Start();
        }

        // 2. Run the Game Engine on the Main Thread
        // This is your "New Loop"
        const int TICKS_PER_SECOND = 30;
        const int SKIP_TICKS = 1000 / TICKS_PER_SECOND;

        while (engine.IsRunning())
        {
            long next_game_tick = Environment.TickCount64 + SKIP_TICKS;

            // Process console commands
            while (consoleQueue.TryPop(out string consoleCommand))
            {
                ProcessConsoleCommand(consoleCommand, engine, ctx, server);
            }

            // Process admin console requests
            while (adminConsole.Requests().TryPop(out AdminRequest adminRequest))
            {
                ProcessAdminCommand(adminRequest, adminConsole, engine, ctx, consoleClient, startMs);
            }

            // B. Update Game World
            engine.Update(0.033f);

            // C. Sleep to maintain framerate
            long sleep_time = next_game_tick - Environment.TickCount64;
            if (sleep_time > 0)
            {
                Thread.Sleep((int)sleep_time);
            }
        }
        // Graceful shutdown
        adminCts.Cancel();
        try
        {
            await adminTask;
        }
        catch
        {
        }
        netCts.Cancel();
        try
        {
            await networkTask;
        }
        catch
        {
        }
        engine.SaveAllPlayers();

        server.Stop();

        return 0;
    }
}
