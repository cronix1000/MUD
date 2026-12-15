using System.Text;
using MudServer.Systems;
using Xunit;

namespace MudServer.Tests;

[Collection("lua-scripts")]
public class Phase8Tests : IDisposable
{
    private readonly GameContext ctx;
    private readonly string originalDirectory;

    public Phase8Tests()
    {
        originalDirectory = Environment.CurrentDirectory;
        Environment.CurrentDirectory = LuaScriptsFactAttribute.FindServerDirectory()!;
        ctx = new GameContext();
        ctx.registry = new Registry();
        ctx.eventBus = new EventBus();
        ctx.time = new TimeData();
        ctx.worldManager = new World.WorldManager(new World.World(), ctx.registry);
        ctx.entityFind = new EntityResolver(ctx.registry);
        ctx.scripts = new MudServer.Scripting.ScriptManager(ctx.registry);
        ctx.scripts.gameContext = ctx;
        ctx.scripts.init();
        ctx.scripts.load_all_scripts("scripts");
        new MessageSystem(ctx).SubscribeToEvents();
    }

    public void Dispose()
    {
        ctx.scripts?.Dispose();
        Environment.CurrentDirectory = originalDirectory;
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

    private EntityID MakePlayer(string region = "floor1")
    {
        EntityID player = ctx.registry!.CreateEntity();
        ClientConnection conn = new() { clientID = 1, playerEntityID = player };
        ctx.registry.AddComponent(player, new ClientComponent { client = conn });
        ctx.registry.AddComponent(player, new NameComponent("Hero"));
        ctx.registry.AddComponent(player, new PlayerComponent { accountID = 1, Name = "Hero" });
        ctx.registry.AddComponent(player, new PositionComponent { roomId = 1, x = 0, y = 0 });
        ctx.registry.AddComponent(player, new RegionComponent { region = region });
        ctx.registry.AddComponent(player, new StatComponent { Health = 50, MaxHealth = 100 });
        return player;
    }

    private EntityID MakeMob(string behaviour, int x = 2, int y = 0)
    {
        EntityID mob = ctx.registry!.CreateEntity();
        ctx.registry.AddComponent(mob, new NameComponent("goblin"));
        ctx.registry.AddComponent(mob, new PositionComponent { roomId = 1, x = x, y = y });
        ctx.registry.AddComponent(mob, new StatComponent { Health = 30, MaxHealth = 30 });
        ctx.registry.AddComponent(mob, new MobComponent { templateId = "goblin" });
        ctx.registry.AddComponent(mob, new BehaviourComponent
        {
            behaviourType = behaviour == "aggressive" ? BehaviourType.aggressive : BehaviourType.passive
        });
        return mob;
    }

    [Fact]
    public void AggressiveMobRetaliatesOnCombatHit()
    {
        EntityID player = MakePlayer();
        EntityID mob = MakeMob("aggressive");

        BehaviorSystem behavior = new(ctx);
        behavior.SetupListeners();

        EventContext ectx = new() { data = new CombatEventData(player, mob) };
        ctx.eventBus!.Publish(EventType.CombatHit, ectx);

        CombatIntentComponent? intent = ctx.registry!.GetComponent<CombatIntentComponent>(mob);
        Assert.NotNull(intent);
        Assert.Equal(mob, intent!.sourceID);
        Assert.Equal(player, intent.targetID);
        Assert.Equal("attack", intent.actionType);
        Assert.False(intent.attackOnce);

        // A second hit while already fighting must not replace the intent.
        ctx.eventBus.Publish(EventType.CombatHit, new EventContext { data = new CombatEventData(player, mob) });
        CombatIntentComponent? same = ctx.registry!.GetComponent<CombatIntentComponent>(mob);
        Assert.Same(intent, same);
    }

    [Fact]
    public void PassiveMobDoesNotRetaliate()
    {
        EntityID player = MakePlayer();
        EntityID mob = MakeMob("passive");

        BehaviorSystem behavior = new(ctx);
        behavior.SetupListeners();

        ctx.eventBus!.Publish(EventType.CombatHit, new EventContext { data = new CombatEventData(player, mob) });

        Assert.False(ctx.registry!.HasComponent<CombatIntentComponent>(mob));
    }

    [Fact]
    public void NonMobVictimIsIgnoredByBehavior()
    {
        EntityID attacker = MakePlayer();
        EntityID victim = MakePlayer("floor1");

        BehaviorSystem behavior = new(ctx);
        behavior.SetupListeners();

        ctx.eventBus!.Publish(EventType.CombatHit, new EventContext { data = new CombatEventData(attacker, victim) });

        Assert.False(ctx.registry!.HasComponent<CombatIntentComponent>(victim));
    }

    [Fact]
    public void UpdateSystemPulseHealsEveryThreeSeconds()
    {
        EntityID player = MakePlayer();
        ctx.registry!.AddComponent(player, new PulseComponent());
        UpdateSystem update = new(ctx);

        StatComponent stats = ctx.registry.GetComponent<StatComponent>(player)!;

        update.Update(2.9f);
        Assert.Equal(50, stats.Health);

        update.Update(0.2f);
        Assert.Equal(55, stats.Health);
        PulseComponent pulse = ctx.registry.GetComponent<PulseComponent>(player)!;
        Assert.True(pulse.timeSince < 0.5f);

        // Pulse never overheals.
        stats.Health = 99;
        update.Update(3.0f);
        Assert.Equal(100, stats.Health);
    }

    [Fact]
    public void UpdateSystemExpiresScheduledEvents()
    {
        EntityID player = MakePlayer();
        ctx.registry!.AddComponent(player, new ScheduledEventComponent { timeLeft = 1.0f, actionID = "potion_brew", targetID = 42 });
        UpdateSystem update = new(ctx);

        update.Update(0.5f);
        Assert.True(ctx.registry.HasComponent<ScheduledEventComponent>(player));

        update.Update(0.6f);
        Assert.False(ctx.registry.HasComponent<ScheduledEventComponent>(player));
    }

    [Fact]
    public void ClimateZoneAdvancesTimeAndAnnouncesPhaseChanges()
    {
        EntityID player = MakePlayer();
        WorldClimateSystem climate = new(ctx);
        climate.CreateClimateZone("floor1", "Tutorial", ZoneClimateComponent.ClimateType.TEMPERATE, true);
        climate.OnPlayerEnteredZone("floor1");

        ZoneClimateComponent zone = climate.GetZoneClimate("floor1")!;
        Assert.Equal((byte)12, zone.gameHour);
        Assert.Equal(TimePhase.AFTERNOON, zone.currentPhase);

        // deltaTime * timeScale (60) means one Update(1.0f) at the default
        // interval advances a full game hour.
        climate.Update(1.0f);
        Assert.Equal((byte)13, zone.gameHour);

        // Jump to 17:00 via SetTime; one more hour crosses into DUSK.
        climate.SetTime("floor1", 17, 1, 0);
        Assert.Equal(TimePhase.DUSK, zone.currentPhase);

        string timeString = climate.GetTimeString("floor1");
        Assert.Contains("5 PM", timeString);
        Assert.Contains("day 1", timeString);
        Assert.Contains("Spring", timeString);
        Assert.Contains("year 1", timeString);

        climate.SetTime("floor1", 21, 1, 0);
        string drained = Drain(ctx.registry!.GetComponent<ClientComponent>(player)!.client!);
        Assert.Contains("Evening settles in as darkness falls.", drained);
    }

    [Fact]
    public void WeatherAnnouncementsReachPlayersInZone()
    {
        EntityID player = MakePlayer();
        WorldClimateSystem climate = new(ctx);
        climate.CreateClimateZone("floor1", "Tutorial", ZoneClimateComponent.ClimateType.TEMPERATE, true);
        climate.OnPlayerEnteredZone("floor1");

        climate.SetWeather("floor1", WeatherCondition.STORM);
        // Effects refresh on the next active-zone update; make the zone indoor so
        // the Markov weather roll cannot move the pin.
        climate.GetZoneClimate("floor1")!.isOutdoor = false;
        climate.Update(1.0f);

        string drained = Drain(ctx.registry!.GetComponent<ClientComponent>(player)!.client!);
        Assert.Contains("Thunder rumbles as a storm rolls in!", drained);

        ZoneClimateComponent zone = climate.GetZoneClimate("floor1")!;
        Assert.Equal(WeatherCondition.STORM, zone.currentWeather);
        Assert.True(zone.visibility < 255);

        string weather = climate.GetWeatherString("floor1");
        Assert.Contains("The weather is Storm.", weather);

        // Environmental effects were applied on entry.
        EnvironmentalEffectComponent effects = ctx.registry!.GetComponent<EnvironmentalEffectComponent>(player)!;
        Assert.Equal(4, effects.effectCount);
    }

    [Fact]
    public void PlayerCountTrackingActivatesAndSleepsZones()
    {
        MakePlayer();
        WorldClimateSystem climate = new(ctx);
        climate.CreateClimateZone("floor1", "Tutorial");

        climate.OnPlayerEnteredZone("floor1");
        climate.OnPlayerEnteredZone("floor1");
        ZoneClimateComponent zone = climate.GetZoneClimate("floor1")!;
        Assert.True(zone.hasActivePlayers);
        Assert.Equal(2u, zone.playerCount);
        Assert.Contains("floor1", climate.GetActiveZones());

        climate.OnPlayerExitedZone("floor1");
        Assert.True(zone.hasActivePlayers);
        climate.OnPlayerExitedZone("floor1");
        Assert.False(zone.hasActivePlayers);
        Assert.Empty(climate.GetActiveZones());
    }

    [Fact]
    public void UndergroundZoneSkipsWeatherUpdates()
    {
        MakePlayer("dungeon1");
        WorldClimateSystem climate = new(ctx);
        climate.CreateClimateZone("dungeon1", "Dungeon", ZoneClimateComponent.ClimateType.UNDERGROUND, false);
        climate.OnPlayerEnteredZone("dungeon1");

        ZoneClimateComponent zone = climate.GetZoneClimate("dungeon1")!;
        climate.SetWeather("dungeon1", WeatherCondition.STORM);
        for (int i = 0; i < 10; i++)
        {
            climate.Update(1.0f);
        }

        // isOutdoor=false: UpdateWeather never runs, weather stays pinned.
        Assert.Equal(WeatherCondition.STORM, zone.currentWeather);
        Assert.Equal((byte)22, zone.gameHour);
    }

    [Fact]
    public void HourToPhaseBoundariesMatchTheCppTable()
    {
        Assert.Equal(TimePhase.NIGHT, ClimateUtils.HourToPhase(0));
        Assert.Equal(TimePhase.NIGHT, ClimateUtils.HourToPhase(3));
        Assert.Equal(TimePhase.DAWN, ClimateUtils.HourToPhase(4));
        Assert.Equal(TimePhase.MORNING, ClimateUtils.HourToPhase(6));
        Assert.Equal(TimePhase.AFTERNOON, ClimateUtils.HourToPhase(12));
        Assert.Equal(TimePhase.AFTERNOON, ClimateUtils.HourToPhase(15));
        Assert.Equal(TimePhase.DUSK, ClimateUtils.HourToPhase(16));
        Assert.Equal(TimePhase.EVENING, ClimateUtils.HourToPhase(18));
        Assert.Equal(TimePhase.EVENING, ClimateUtils.HourToPhase(23));
    }
}
