using System.Security.Cryptography;
using System.Text;

namespace MudServer.Core;

public sealed class GameEngine
{
    public ThreadSafeQueue<ClientInput> inputQueue;
    public Dictionary<int, ClientConnection> sessions = new();

    public GameContext gameContext;
    public World.World world;
    public Scripting.ScriptEventBridge? scriptEventBridge;

    public float time = 0;

    public NetworkSystem networkSystem;
    public SaveSystem saveSystem;
    public CleanUpSystem cleanSystem;
    public CombatSystem combatSystem;
    public MovementSystem movementSystem;
    public TargetingSystem targetingSystem;
    public VisualStateSystem visualStateSystem;
    public NetworkSyncSystem networkSyncSystem;
    public MessageSystem messageSystem;
    public InteractionSystem interactionSystem;
    public InventorySystem invSystem;
    public SkillSystem skillSystem;
    public RespawnSystem respawnSystem;
    public CraftSystem craftSystem;
    public BehaviorSystem behaviorSystem;
    public UpdateSystem updateSystem;
    public WorldClimateSystem climateSystem;
    public AmbientAISystem ambientAISystem;

    private volatile bool isRunning = true;

    public GameEngine(GameContext ctx, ThreadSafeQueue<ClientInput> input)
    {
        gameContext = ctx;
        isRunning = true;
        inputQueue = input;
        string? dbUrl = Environment.GetEnvironmentVariable("MUD_DATABASE_URL");
        if (string.IsNullOrEmpty(dbUrl))
        {
            Console.Error.WriteLine("FATAL: MUD_DATABASE_URL is required (e.g. postgresql://mud_prod:...@postgres:5432/mud_prod)");
            Environment.Exit(1);
        }

        world = new World.World();
        gameContext.registry = new Registry();
        gameContext.eventBus = new EventBus();
        gameContext.scripts = new ScriptManager(gameContext.registry);
        gameContext.scripts.gameContext = gameContext;
        gameContext.worldManager = new WorldManager(world, gameContext.registry);
        gameContext.scripts.init();
        gameContext.scripts.load_all_scripts("scripts");
        gameContext.scripts.lua.DoString("print('Hello from Lua')");
        scriptEventBridge = new Scripting.ScriptEventBridge(gameContext.eventBus, gameContext.scripts);
        Console.Error.WriteLine("[GameEngine] backend=postgres");
        gameContext.db = new PostgresDatabase();
        if (!gameContext.db.Connect(dbUrl))
        {
            // The C++ ctor lets the first pqxx query throw and terminate the process;
            // exit cleanly instead of booting an empty world.
            Console.Error.WriteLine("FATAL: could not connect to MUD_DATABASE_URL at boot");
            Environment.Exit(1);
        }
        gameContext.entityFind = new EntityResolver(gameContext.registry);

        // 3. Link the manager back to the context

        gameContext.time = new TimeData();
        gameContext.factories = new FactoryManager(gameContext);

        // Initialize new command system
        gameContext.commandRegistry = new CommandRegistry(gameContext);
        CommandInitializer.RegisterAllCommands(gameContext.commandRegistry);

        // 3. initialize systems
        movementSystem = new MovementSystem(gameContext);
        networkSystem = new NetworkSystem(gameContext);
        networkSyncSystem = new NetworkSyncSystem(gameContext);
        invSystem = new InventorySystem(gameContext);
        behaviorSystem = new BehaviorSystem(gameContext);
        updateSystem = new UpdateSystem(gameContext);
        combatSystem = new CombatSystem(gameContext);
        gameContext.combatSystem = combatSystem;
        skillSystem = new SkillSystem(gameContext);
        respawnSystem = new RespawnSystem(gameContext);
        visualStateSystem = new VisualStateSystem(gameContext);
        climateSystem = new WorldClimateSystem(gameContext);
        ambientAISystem = new AmbientAISystem(gameContext);
        interactionSystem = new InteractionSystem(gameContext);
        messageSystem = new MessageSystem(gameContext);
        saveSystem = new SaveSystem(gameContext);
        cleanSystem = new CleanUpSystem(gameContext);
        targetingSystem = new TargetingSystem(gameContext);
        craftSystem = new CraftSystem(gameContext);

        // Initialize climate zones for each loaded region
        // This will be called after regions are loaded
        InitializeClimateZones();

        // Add and global entity as 1
        gameContext.registry.CreateEntity();

        gameContext.factories.LoadAllData();

        AbilityCommandHandler.RegisterSkillVerbs(gameContext.commandRegistry!, gameContext);

        //4. Initilise scripts that need to be run right away (e.g event listeners)
        messageSystem.SubscribeToEvents();
        networkSystem.SetupListeners();
        behaviorSystem.SetupListeners();
    }

    private static string GenerateSalt(int length = 16)
    {
        const string charset = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz!@#$%^&*";

        Random rng = new();
        StringBuilder salt = new(length);
        for (int i = 0; i < length; ++i)
        {
            salt.Append(charset[rng.Next(charset.Length)]);
        }
        return salt.ToString();
    }

    public int CreatePlayer(ClientConnection clientID, string username, string password, PlayerData playerData)
    {
        string salt = GenerateSalt();
        string combined = password + salt;
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(combined))).ToLowerInvariant();

        int newID = gameContext.db!.CreatePlayerRow(username, hash, salt);
        return newID;
    }

    public int LoadPlayer(ClientConnection socket, string username)
    {
        // The Factory handles checking the DB and attaching all components
        EntityID id = gameContext.factories!.player.LoadPlayer(username, socket);

        if (id == -1)
        {
            Console.WriteLine($"Failed to load or create player {username}");
            return -1;
        }

        ClientComponent? client = gameContext.registry!.GetComponent<ClientComponent>(id);
        if (client is not null)
        {
            EventContext ectx = new() { data = new RoomEventData(id, gameContext.registry.GetComponent<PositionComponent>(id)!.roomId) };
            gameContext.eventBus!.Publish(EventType.RoomEntered, ectx);
            gameContext.registry.AddComponent<PositionChangedComponent>(id);
        }

        Console.WriteLine($"Player {username} logged in as Entity {id}");
        return id;
    }

    public void Update(float deltaTime)
    {
        time += deltaTime;

        ProcessInputs();

        gameContext.time!.deltaTime = deltaTime;
        gameContext.time.globalTime += (double)deltaTime;

        movementSystem.MovementSystemRun();
        targetingSystem.Run(deltaTime);         // Resolve ambiguous targets
        interactionSystem.run();
        visualStateSystem.Update(deltaTime);
        networkSyncSystem.Run(deltaTime);
        invSystem.Run(deltaTime);
        behaviorSystem.Run(deltaTime);          // AI decision making
        skillSystem.Run(deltaTime);
        combatSystem.run();
        craftSystem.run();
        updateSystem.Update(deltaTime);
        respawnSystem.Update(deltaTime);
        climateSystem.Update(deltaTime);
        ambientAISystem.Update(deltaTime);
        gameContext.eventBus!.CallDefferedCalls();
        cleanSystem.run();
        saveSystem.Run(deltaTime);
        networkSystem.FlushQueues();
    }

    public bool IsRunning()
    {
        return isRunning;
    }

    public ClientConnection? GetClientById(int clientId)
    {
        if (sessions.TryGetValue(clientId, out ClientConnection? client))
        {
            return client;
        }
        return null;
    }

    public void ProcessInputs()
    {
        // "TryPop" returns true if it got data, false if empty.
        // We loop until the queue is empty so we handle ALL commands
        // that arrived since the last frame.
        while (inputQueue.TryPop(out ClientInput input))
        {
            // 1. Find which Entity belongs to this Client
            // (You likely have a helper or map for this)

            ClientConnection? client = sessions.TryGetValue(input.clientID, out ClientConnection? c) ? c : null;

            if (input.kind == ClientInputKind.Line)
            {
                List<string> inputStringVector = new();
                foreach (string token in input.rawText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                {
                    inputStringVector.Add(token);
                }

                if (inputStringVector.Count > 0 && client is not null && client.HasState())
                {
                    client.TopState()!.HandleInput(client, inputStringVector);
                }
            }
            else if (input.kind == ClientInputKind.Disconnected)
            {
                HandleDisconnect(input.clientID);
            }
            else if (input.kind == ClientInputKind.Connected)
            {
                sessions[input.clientID] = input.connection!;
                input.connection!.PushState(new MainMenuState());
            }
            else if (input.kind == ClientInputKind.Gmcp)
            {
                // Deliberate difference from C++: inbound GMCP is dispatched here on
                // the game thread instead of the network thread (see plan findings).
                if (client is not null && client.HasState())
                {
                    client.TopState()!.HandleGMCP(client, input.gmcpModule, input.gmcpJson);
                }
            }
        }
    }

    public void HandleDisconnect(int clientID)
    {
        if (sessions.Remove(clientID, out ClientConnection? connection))
        {
            EntityID id = connection.playerEntityID;
            if (id == -1) return;
            gameContext.registry!.AddComponent<DestroyTag>(id);
            saveSystem.SaveNow(id);
            // Save

            // Do a cascace search for all items
            // Get Inv
            InventoryComponent? inv = gameContext.registry.GetComponent<InventoryComponent>(id);
            EquipmentComponent? equip = gameContext.registry.GetComponent<EquipmentComponent>(id);
            if (inv is not null)
            {
                foreach (EntityID item in inv.items)
                {
                    gameContext.registry.AddComponent<DestroyTag>(item);
                }
            }
            if (equip is not null)
            {
                foreach (KeyValuePair<EquipmentSlot, int> pair in equip.slots)
                {
                    gameContext.registry.AddComponent<DestroyTag>(pair.Value);
                }
            }
        }
    }

    public void SaveAllPlayers()
    {
        foreach (KeyValuePair<int, ClientConnection> pair in sessions)
        {
            if (pair.Value.playerEntityID == -1) continue;
            saveSystem.SaveNow(pair.Value.playerEntityID);
        }
    }

    // Allow the game to close itself (e.g., from a "shutdown" command)
    public void Quit()
    {
        isRunning = false;
    }

    public GameContext GetGameContext()
    {
        return gameContext;
    }

    public GameContext GetContext()
    {
        return gameContext;
    }

    private void InitializeClimateZones()
    {
        // Get all unique regions from loaded rooms
        SortedDictionary<string, int> uniqueRegions = new();

        foreach (EntityID entity in gameContext.registry!.view<RegionComponent>())
        {
            RegionComponent? region = gameContext.registry.GetComponent<RegionComponent>(entity);
            if (region is not null)
            {
                uniqueRegions[region.region] = 1;
            }
        }

        // Create a climate zone for each unique region
        foreach (string regionId in uniqueRegions.Keys)
        {
            // Skip if already exists
            if (climateSystem.GetZoneClimate(regionId) is not null)
            {
                continue;
            }

            // Create climate zone with default settings
            // You can customize based on region ID (e.g., floor1, floor2, dungeon, etc.)
            ZoneClimateComponent.ClimateType climateType = ZoneClimateComponent.ClimateType.TEMPERATE;
            bool isOutdoor = true;

            // Customize based on region name patterns
            if (regionId.Contains("dungeon") ||
                regionId.Contains("cave") ||
                regionId.Contains("underground"))
            {
                climateType = ZoneClimateComponent.ClimateType.UNDERGROUND;
                isOutdoor = false;
            }
            else if (regionId.Contains("desert") ||
                     regionId.Contains("arid"))
            {
                climateType = ZoneClimateComponent.ClimateType.ARID;
            }
            else if (regionId.Contains("snow") ||
                     regionId.Contains("ice") ||
                     regionId.Contains("arctic"))
            {
                climateType = ZoneClimateComponent.ClimateType.ARCTIC;
            }
            else if (regionId.Contains("tropical") ||
                     regionId.Contains("jungle"))
            {
                climateType = ZoneClimateComponent.ClimateType.TROPICAL;
            }
            else if (regionId.Contains("magic") ||
                     regionId.Contains("ethereal"))
            {
                climateType = ZoneClimateComponent.ClimateType.MAGICAL;
            }

            climateSystem.CreateClimateZone(regionId, regionId, climateType, isOutdoor);
        }
    }

    public void OnPlayerChangedZone(int playerEntityId, string oldZone, string newZone)
    {
        // Notify climate system of zone changes
        if (oldZone.Length > 0)
        {
            climateSystem.OnPlayerExitedZone(oldZone);
            ambientAISystem.OnPlayerExitedZone(oldZone);
        }

        if (newZone.Length > 0)
        {
            climateSystem.OnPlayerEnteredZone(newZone);
            ambientAISystem.OnPlayerEnteredZone(newZone);
        }
    }
}
