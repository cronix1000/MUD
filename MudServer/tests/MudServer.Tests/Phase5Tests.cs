using System.Text;
using NLua;
using MudServer.Scripting;
using MudServer.Systems;
using Xunit;

namespace MudServer.Tests;

[Collection("lua-scripts")]
public class Phase5Tests : IDisposable
{
    private readonly GameContext ctx;
    private readonly ScriptManager scripts = null!;
    private readonly string originalDirectory;

    public Phase5Tests()
    {
        originalDirectory = Environment.CurrentDirectory;
        Environment.CurrentDirectory = LuaScriptsFactAttribute.FindServerDirectory()!;
        ctx = new GameContext();
        ctx.registry = new Registry();
        ctx.eventBus = new EventBus();
        ctx.time = new TimeData();
        ctx.worldManager = new World.WorldManager(new World.World(), ctx.registry);
        ctx.entityFind = new EntityResolver(ctx.registry);
        ctx.scripts = new ScriptManager(ctx.registry);
        ctx.scripts.gameContext = ctx;
        ctx.scripts.init();
        ctx.scripts.load_all_scripts("scripts");
    }

    public void Dispose()
    {
        scripts?.Dispose();
        Environment.CurrentDirectory = originalDirectory;
    }

    private ClientConnection MakeClient(EntityID playerEntity)
    {
        ClientConnection client = new() { consoleAdmin = true, clientID = 1, playerEntityID = playerEntity };
        client.SetEngine(null);
        return client;
    }

    private static string Drain(ClientConnection client)
    {
        StringBuilder sb = new();
        while (client.outbound.TryPop(out OutboundPacket? pkt))
        {
            sb.Append(Encoding.UTF8.GetString(pkt.data));
        }
        return sb.ToString();
    }

    private static string DrainMessages(ClientComponent comp)
    {
        StringBuilder sb = new();
        foreach (GameMessage msg in comp.messageQueue)
        {
            sb.Append('[').Append(msg.type).Append("] ").Append(msg.consoleText).Append('\n');
        }
        comp.ClearMessageQueue();
        return sb.ToString();
    }

    private EntityID MakeRoom(int roomId, string name, string description)
    {
        EntityID room = ctx.registry!.CreateEntity();
        ctx.registry.AddComponent(room, new RoomIdentityComponent
        {
            roomId = roomId,
            name = name,
            description = description,
            regionId = "floor1"
        });
        return room;
    }

    private EntityID MakePlayer(int roomId, int x = 0, int y = 0)
    {
        EntityID player = ctx.registry!.CreateEntity();
        ClientConnection conn = MakeClient(player);
        ctx.registry.AddComponent(player, new ClientComponent { client = conn });
        ctx.registry.AddComponent(player, new NameComponent("Tester"));
        ctx.registry.AddComponent(player, new PositionComponent { roomId = roomId, x = x, y = y });
        ctx.registry.AddComponent(player, new StatComponent { Health = 90, MaxHealth = 100, Mana = 40, MaxMana = 50 });
        ctx.registry.AddComponent(player, new VisualComponent { symbol = "@", color = "&r" });
        ctx.registry.AddComponent(player, new PermissionComponent(10));
        return player;
    }

    [Fact]
    public void CommandChainSplitsOnSemicolonSpaceAndLowercases()
    {
        List<List<string>> commands = CommandChain.Parse("Look NORTH; drop sword");
        Assert.Equal(2, commands.Count);
        Assert.Equal(new List<string> { "look", "north" }, commands[0]);
        Assert.Equal(new List<string> { "drop", "sword" }, commands[1]);
        Assert.Empty(CommandChain.Parse("   "));
    }

    [Fact]
    public void CommandTrieLaterRegistrationOverwritesAlias()
    {
        EntityID player = ctx.registry!.CreateEntity();
        ctx.registry.AddComponent(player, new PermissionComponent(10));
        ClientConnection client = MakeClient(player);

        CommandRegistry registry = new(ctx);
        // C++ registration order: ItemCommandHandler (aliases i -> inventory)
        // registers before LookCommandHandler (aliases i -> inspect); Insert
        // overwrites with no collision check, so the later inspect wins.
        registry.RegisterWithAliases("inventory", (c, p, g) => CommandResult.Success("INV"), new List<string> { "i" }, PermissionLevel.Player);
        registry.RegisterWithAliases("inspect", (c, p, g) => CommandResult.Success("INSPECT"), new List<string> { "i" }, PermissionLevel.Player);

        Assert.True(registry.HasCommand("i"));
        registry.Execute(client, "i");
        Assert.Contains("INSPECT", Drain(client));
    }

    [Fact]
    public void MovementHandlerAndSystemMoveBetweenRooms()
    {
        EntityID room1 = MakeRoom(1, "Room One", "first");
        EntityID room2 = MakeRoom(2, "Room Two", "second");
        // AttemptMove refuses rooms without a layout ("in a void"); a 1x1 floor
        // grid makes north fall out of bounds and into the exit lookup.
        ctx.registry!.AddComponent(room1, new RoomLayoutComponent { width = 1, height = 1, terrainGrid = new int[] { '.' } });
        ctx.registry.AddComponent(room2, new RoomSpawnComponent { spawnX = 0, spawnY = 0 });
        ctx.registry.AddComponent(room1, new RoomExitsComponent());
        ((RoomExitsComponent)ctx.registry.GetComponent<RoomExitsComponent>(room1)!).exits[Direction.North] = new RoomExit { direction = Direction.North, targetRoomId = 2 };

        EntityID player = MakePlayer(1);
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;
        int roomEnteredEvents = 0;
        ctx.eventBus!.Subscribe(EventType.RoomEntered, _ => roomEnteredEvents++);

        CommandRegistry registry = new(ctx);
        MovementCommandHandler.RegisterAll(registry);
        registry.Execute(ctx.registry.GetComponent<ClientComponent>(player)!.client!, "north");

        MovementSystem movement = new(ctx);
        movement.MovementSystemRun();

        PositionComponent pos = ctx.registry.GetComponent<PositionComponent>(player)!;
        Assert.Equal(2, pos.roomId);
        Assert.Equal(1, roomEnteredEvents);
        Assert.True(ctx.registry.HasComponent<PositionChangedComponent>(player));
        Assert.False(ctx.registry.HasComponent<MoveIntentComponent>(player));
    }

    [Fact]
    public void MovementIntoVoidQueuesNoRoomThere()
    {
        MakeRoom(1, "Room One", "first");
        EntityID player = MakePlayer(1);
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;

        CommandRegistry registry = new(ctx);
        MovementCommandHandler.RegisterAll(registry);
        registry.Execute(clientComp.client!, "west");

        MovementSystem movement = new(ctx);
        movement.MovementSystemRun();

        PositionComponent pos = ctx.registry.GetComponent<PositionComponent>(player)!;
        Assert.Equal(1, pos.roomId);
        Assert.Contains("No Room there", Drain(clientComp.client!));
    }

    [Fact]
    public void BareLookRendersRoomDescriptionAndExits()
    {
        EntityID room = MakeRoom(1, "Super tutorial", "le tutorial");
        EntityID roomEntity = ctx.registry!.view<RoomIdentityComponent>()[0];
        ctx.registry.AddComponent(roomEntity, new RoomExitsComponent());
        ((RoomExitsComponent)ctx.registry.GetComponent<RoomExitsComponent>(roomEntity)!).exits[Direction.North] = new RoomExit { direction = Direction.North, targetRoomId = 2 };
        ((RoomExitsComponent)ctx.registry.GetComponent<RoomExitsComponent>(roomEntity)!).exits[Direction.West] = new RoomExit { direction = Direction.West, targetRoomId = 3 };

        EntityID player = MakePlayer(1);
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;

        CommandRegistry registry = new(ctx);
        LookCommandHandler.RegisterAll(registry);
        registry.Execute(clientComp.client!, "look");

        string look = DrainMessages(clientComp);
        Assert.Contains("[look]", look);
        Assert.Contains("Super tutorial", look);
        Assert.Contains("le tutorial", look);
        Assert.Contains("Exits: north, west", look);
    }

    [Fact]
    public void UnknownCommandRepliesAndAliasLResolvesLook()
    {
        EntityID room = MakeRoom(1, "Room One", "first");
        EntityID player = MakePlayer(1);
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;

        CommandRegistry registry = new(ctx);
        LookCommandHandler.RegisterAll(registry);
        registry.Execute(clientComp.client!, "frobnicate");
        Assert.Contains("I don't understand that command.", Drain(clientComp.client!));

        registry.Execute(clientComp.client!, "l");
        Assert.Contains("[look]", DrainMessages(clientComp));
    }

    [Fact]
    public void LookAroundListsNearbyEntitiesBriefly()
    {
        EntityID room = MakeRoom(1, "Room One", "first");
        EntityID player = MakePlayer(1, 0, 0);
        EntityID mob = ctx.registry!.CreateEntity();
        ctx.registry.AddComponent(mob, new NameComponent("forest spider"));
        ctx.registry.AddComponent(mob, new DescriptionComponent { description = "hairy" });
        ctx.registry.AddComponent(mob, new PositionComponent { roomId = 1, x = 1, y = 0 });
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;

        CommandRegistry registry = new(ctx);
        LookCommandHandler.RegisterAll(registry);
        registry.Execute(clientComp.client!, "look around");

        string look = DrainMessages(clientComp);
        Assert.Contains("You see here:", look);
        Assert.Contains("forest spider — hairy", look);
    }

    [Fact]
    public void TargetingSystemResolvesSingleHitToCombatIntent()
    {
        EntityID room = MakeRoom(1, "Room One", "first");
        EntityID player = MakePlayer(1, 0, 0);
        EntityID mob = ctx.registry!.CreateEntity();
        ctx.registry.AddComponent(mob, new NameComponent("goblin"));
        ctx.registry.AddComponent(mob, new PositionComponent { roomId = 1, x = 1, y = 0 });
        ctx.registry.AddComponent(mob, new StatComponent { Health = 30, MaxHealth = 30 });

        ctx.registry.AddComponent(player, new TargetingIntentComponent
        {
            sourceID = player,
            targetName = "goblin",
            queryTokens = new List<string> { "goblin" },
            verb = "attack"
        });

        TargetingSystem targeting = new(ctx);
        targeting.Run(0.033f);

        Assert.False(ctx.registry.HasComponent<TargetingIntentComponent>(player));
        CombatIntentComponent? combat = ctx.registry.GetComponent<CombatIntentComponent>(player);
        Assert.NotNull(combat);
        Assert.Equal(mob, combat!.targetID);
        Assert.Equal("attack", combat.actionType);
    }

    [Fact]
    public void TargetingSystemPromptsOnAmbiguityAndExpires()
    {
        EntityID room = MakeRoom(1, "Room One", "first");
        EntityID player = MakePlayer(1, 0, 0);
        foreach (string mobName in new[] { "goblin", "goblin" })
        {
            EntityID mob = ctx.registry!.CreateEntity();
            ctx.registry.AddComponent(mob, new NameComponent(mobName));
            ctx.registry.AddComponent(mob, new PositionComponent { roomId = 1, x = 1, y = 0 });
            ctx.registry.AddComponent(mob, new StatComponent { Health = 30, MaxHealth = 30 });
        }
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;

        ctx.registry.AddComponent(player, new TargetingIntentComponent
        {
            sourceID = player,
            targetName = "goblin",
            queryTokens = new List<string> { "goblin" },
            verb = "attack",
            promptExpireTime = 5.0f
        });

        TargetingSystem targeting = new(ctx);
        targeting.Run(0.033f);

        Assert.True(ctx.registry.HasComponent<TargetingIntentComponent>(player));
        string prompt = DrainMessages(clientComp);
        Assert.Contains("targeting_prompt", prompt);
        Assert.Contains("Multiple goblin found:", prompt);
        Assert.Equal(2, ctx.registry.GetComponent<TargetingIntentComponent>(player)!.candidates.Count);

        targeting.Run(6.0f);
        Assert.False(ctx.registry.HasComponent<TargetingIntentComponent>(player));
        Assert.Contains("targeting_expired", DrainMessages(clientComp));
    }

    [Fact]
    public void MovementSystemFiresRoomOnEnterScriptHook()
    {
        EntityID room1 = MakeRoom(1, "Room One", "first");
        EntityID room2 = MakeRoom(2, "Room Two", "second");
        // AttemptMove refuses rooms without a layout ("in a void"); a 1x1 floor
        // grid makes north fall out of bounds and into the exit lookup.
        ctx.registry!.AddComponent(room1, new RoomLayoutComponent { width = 1, height = 1, terrainGrid = new int[] { '.' } });
        ctx.registry.AddComponent(room2, new RoomSpawnComponent { spawnX = 0, spawnY = 0 });
        ctx.registry.AddComponent(room1, new RoomExitsComponent());
        ((RoomExitsComponent)ctx.registry.GetComponent<RoomExitsComponent>(room1)!).exits[Direction.North] = new RoomExit { direction = Direction.North, targetRoomId = 2 };

        ctx.registry.AddComponent(room2, new ScriptComponent());
        ((ScriptComponent)ctx.registry.GetComponent<ScriptComponent>(room2)!).scripts_path["on_enter"] = "phase5_on_enter";
        ctx.scripts!.lua.DoString("on_enter_room = -1; function phase5_on_enter(entity_id, room_id) on_enter_room = room_id end");

        EntityID player = MakePlayer(1);
        ctx.registry.AddComponent(player, new MoveIntentComponent { direction = Direction.North });

        MovementSystem movement = new(ctx);
        movement.MovementSystemRun();

        Assert.Equal(2, ctx.registry.GetComponent<PositionComponent>(player)!.roomId);
        Assert.Equal(2L, Convert.ToInt64(ctx.scripts.lua["on_enter_room"]));
    }

    [Fact]
    public void NetworkSyncSystemRegeneratesAndSendsPromptOnVitalsChange()
    {
        EntityID room = MakeRoom(1, "Room One", "first");
        EntityID player = MakePlayer(1);
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;
        NetworkSyncSystem sync = new(ctx);

        ctx.registry.AddComponent<VitalsChangedComponent>(player);
        sync.Run(0.033f);
        Assert.False(ctx.registry.HasComponent<VitalsChangedComponent>(player));
        Assert.Contains("90/100 hp", Drain(clientComp.client!));

        sync.Run(3.0f);
        StatComponent stats = ctx.registry.GetComponent<StatComponent>(player)!;
        Assert.Equal(91, stats.Health);
        Assert.Equal(41, stats.Mana);
        string prompt = Drain(clientComp.client!);
        Assert.Contains("91/100 hp", prompt);
        Assert.Contains("41 mp", prompt);
    }

    [Fact]
    public void MessageSystemEquippedFallbackReachesThePlayer()
    {
        EntityID player = MakePlayer(1);
        EntityID item = ctx.registry!.CreateEntity();
        ctx.registry.AddComponent(item, new NameComponent("iron axe"));
        ctx.registry.AddComponent(player, new EquipmentComponent());

        MessageSystem messages = new(ctx);
        messages.SubscribeToEvents();

        EventContext ectx = new() { data = new ItemEquippedEventData(player, item, EquipmentSlot.MainArm) };
        ctx.eventBus!.Publish(EventType.ItemEquipped, ectx);

        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;
        Assert.Contains("You equip iron axe.", Drain(clientComp.client!));
    }

    [Fact]
    public void InteractionMessageExpandsTokensAndResolvesOverrides()
    {
        EntityID item = ctx.registry!.CreateEntity();
        ctx.registry.AddComponent(item, new InteractionOverrideComponent());
        ((InteractionOverrideComponent)ctx.registry.GetComponent<InteractionOverrideComponent>(item)!).overrides["look"] = new List<string> { "The {name} gleams." };

        InteractionMessage.ResolveResult? resolved = InteractionMessage.Resolve(ctx.registry, item, "look", new Dictionary<string, string> { { "name", "iron axe" } });
        Assert.NotNull(resolved);
        Assert.True(resolved!.fromOverride);
        Assert.Equal("The iron axe gleams.", resolved.message);

        Assert.Null(InteractionMessage.Resolve(ctx.registry, item, "drop"));
        Assert.Null(InteractionMessage.Resolve(ctx.registry, 999999, "look"));
        Assert.Equal("a b", InteractionMessage.ExpandTokens("{x} {y}", new Dictionary<string, string> { { "x", "a" }, { "y", "b" } }));
    }
}
