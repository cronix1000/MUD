using System.Text;
using MudServer.Scripting;
using MudServer.Systems;
using Xunit;

namespace MudServer.Tests;

[Collection("lua-scripts")]
public class Phase6Tests : IDisposable
{
    private readonly GameContext ctx;
    private readonly ScriptManager scripts = null!;
    private readonly string originalDirectory;

    public Phase6Tests()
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
        new MessageSystem(ctx).SubscribeToEvents();
    }

    public void Dispose()
    {
        scripts?.Dispose();
        Environment.CurrentDirectory = originalDirectory;
    }

    private EntityID MakePlayer(int roomId)
    {
        EntityID player = ctx.registry!.CreateEntity();
        ClientConnection conn = new() { consoleAdmin = true, clientID = 1, playerEntityID = player };
        ctx.registry.AddComponent(player, new ClientComponent { client = conn });
        ctx.registry.AddComponent(player, new NameComponent("Tester"));
        ctx.registry.AddComponent(player, new PositionComponent { roomId = roomId, x = 0, y = 0 });
        ctx.registry.AddComponent(player, new StatComponent { Health = 50, MaxHealth = 100, Mana = 20, MaxMana = 50 });
        ctx.registry.AddComponent(player, new InventoryComponent());
        ctx.registry.AddComponent(player, new EquipmentComponent());
        ctx.registry.AddComponent(player, new PermissionComponent(10));
        return player;
    }

    private EntityID MakeItem(string name, int roomId, int x = 0, int y = 0)
    {
        EntityID item = ctx.registry!.CreateEntity();
        ctx.registry.AddComponent(item, new NameComponent(name));
        ctx.registry.AddComponent(item, new ItemComponent { templateName = name });
        ctx.registry.AddComponent(item, new PositionComponent { roomId = roomId, x = x, y = y });
        return item;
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

    private CommandRegistry MakeRegistry()
    {
        CommandRegistry registry = new(ctx);
        CommandInitializer.RegisterAllCommands(registry);
        return registry;
    }

    [Fact]
    public void PickupFlowMovesItemIntoInventory()
    {
        EntityID player = MakePlayer(1);
        EntityID item = MakeItem("rusty dagger", 1);

        CommandRegistry registry = MakeRegistry();
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;
        registry.Execute(clientComp.client!, "get dagger");

        InteractionSystem interaction = new(ctx);
        interaction.run();

        InventoryComponent inv = ctx.registry.GetComponent<InventoryComponent>(player)!;
        Assert.Contains(item, inv.items);
        Assert.False(ctx.registry.HasComponent<PositionComponent>(item));
        Assert.True(ctx.registry.HasComponent<PlayerDirtyComponent>(player));
        Assert.Contains("Item added", Drain(clientComp.client!));
    }

    [Fact]
    public void PickupRespectsInventoryCapacity()
    {
        EntityID player = MakePlayer(1);
        EntityID item = MakeItem("rock", 1);
        InventoryComponent inv = ctx.registry!.GetComponent<InventoryComponent>(player)!;
        inv.max_slots = 0;

        CommandRegistry registry = MakeRegistry();
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;
        registry.Execute(clientComp.client!, "get rock");

        InteractionSystem interaction = new(ctx);
        interaction.run();

        Assert.Empty(inv.items);
        Assert.True(ctx.registry.HasComponent<PositionComponent>(item));
        Assert.Contains("Inventory Full", Drain(clientComp.client!));
    }

    [Fact]
    public void DropFlowPlacesItemOnGroundAndPublishes()
    {
        EntityID player = MakePlayer(1);
        EntityID item = MakeItem("old boot", -1);
        InventoryComponent inv = ctx.registry!.GetComponent<InventoryComponent>(player)!;
        inv.items.Add(item);

        int droppedEvents = 0;
        ctx.eventBus!.Subscribe(EventType.ItemDropped, _ => droppedEvents++);

        CommandRegistry registry = MakeRegistry();
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;
        registry.Execute(clientComp.client!, "drop boot");

        InteractionSystem interaction = new(ctx);
        interaction.run();

        Assert.Empty(inv.items);
        PositionComponent pos = ctx.registry.GetComponent<PositionComponent>(item)!;
        Assert.Equal(1, pos.roomId);
        Assert.Equal(1, droppedEvents);
        Assert.True(ctx.registry.HasComponent<InventoryChangedComponent>(player));
    }

    [Fact]
    public void EquipArmourAutoPicksSlotAndRecalculates()
    {
        EntityID player = MakePlayer(1);
        EntityID helm = ctx.registry!.CreateEntity();
        ctx.registry.AddComponent(helm, new NameComponent("leather cap"));
        ctx.registry.AddComponent(helm, new ItemComponent { templateName = "cap", allowedSlots = new List<EquipmentSlot> { EquipmentSlot.Helmet } });
        ctx.registry.AddComponent(helm, new ArmourComponent { defense = 4, magicDefense = 1 });
        ctx.registry.AddComponent(player, new BaseStatComponent { Armour = 0, MagicDefense = 0, MaxHealth = 100, MaxMana = 50 });
        InventoryComponent inv = ctx.registry.GetComponent<InventoryComponent>(player)!;
        inv.items.Add(helm);

        int equippedEvents = 0;
        ctx.eventBus!.Subscribe(EventType.ItemEquipped, _ => equippedEvents++);

        CommandRegistry registry = MakeRegistry();
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;
        registry.Execute(clientComp.client!, "equip cap");

        InventorySystem inventory = new(ctx);
        inventory.Run(0.033f);

        EquipmentComponent equipment = ctx.registry.GetComponent<EquipmentComponent>(player)!;
        Assert.True(equipment.slots.TryGetValue(EquipmentSlot.Helmet, out int equipped) && equipped == helm);
        Assert.Empty(inv.items);
        Assert.Equal(1, equippedEvents);
        Assert.Equal(4, ctx.registry.GetComponent<StatComponent>(player)!.Armour);
        Assert.Equal(1, ctx.registry.GetComponent<StatComponent>(player)!.MagicDefense);
        Assert.Contains("You equip leather cap.", Drain(clientComp.client!));
    }

    [Fact]
    public void UnequipReturnsItemToInventory()
    {
        EntityID player = MakePlayer(1);
        EntityID helm = ctx.registry!.CreateEntity();
        ctx.registry.AddComponent(helm, new NameComponent("leather cap"));
        ctx.registry.AddComponent(helm, new ArmourComponent { defense = 4, magicDefense = 1 });
        ctx.registry.AddComponent(helm, new ItemComponent { templateName = "cap", allowedSlots = new List<EquipmentSlot> { EquipmentSlot.Helmet } });
        ctx.registry.AddComponent(player, new BaseStatComponent());
        EquipmentComponent equipment = ctx.registry.GetComponent<EquipmentComponent>(player)!;
        equipment.slots[EquipmentSlot.Helmet] = helm;
        InventorySystem inventory = new(ctx);
        inventory.RecalculateStats(player);
        Assert.Equal(4, ctx.registry.GetComponent<StatComponent>(player)!.Armour);

        CommandRegistry registry = MakeRegistry();
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;
        registry.Execute(clientComp.client!, "remove cap");

        inventory.Run(0.033f);

        Assert.False(equipment.slots.ContainsKey(EquipmentSlot.Helmet));
        InventoryComponent inv = ctx.registry.GetComponent<InventoryComponent>(player)!;
        Assert.Contains(helm, inv.items);
        Assert.Equal(0, ctx.registry.GetComponent<StatComponent>(player)!.Armour);
        Assert.Contains("You remove leather cap.", Drain(clientComp.client!));
    }

    [Fact]
    public void InventoryCommandListsItems()
    {
        EntityID player = MakePlayer(1);
        EntityID item = MakeItem("rusty dagger", -1);
        InventoryComponent inv = ctx.registry!.GetComponent<InventoryComponent>(player)!;
        inv.items.Add(item);

        CommandRegistry registry = MakeRegistry();
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;
        registry.Execute(clientComp.client!, "inventory");

        string sheet = DrainMessages(clientComp) + Drain(clientComp.client!);
        Assert.Contains("INVENTORY", sheet);
        Assert.Contains("rusty dagger", sheet);
        Assert.Contains("General", sheet);
    }

    [Fact]
    public void StatsSheetShowsLevelVitalsAndEmptySkills()
    {
        EntityID player = MakePlayer(1);
        ctx.registry!.AddComponent(player, new LevelComponent { Level = 3, Exp = 120 });
        ctx.registry.AddComponent(player, new SkillHolderComponent());

        CommandRegistry registry = MakeRegistry();
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;
        registry.Execute(clientComp.client!, "stats");

        GameMessage msg = clientComp.messageQueue[0];
        Assert.Equal("stats", msg.type);
        Assert.Contains("Tester", msg.consoleText);
        Assert.Contains("Level &w3", msg.consoleText);
        Assert.Contains("120/300", msg.consoleText);
        Assert.Contains("50/100", msg.consoleText);
        Assert.Contains("none yet", msg.consoleText);
        JsonObject json = JsonNode.Parse(msg.jsonData)!.AsObject();
        Assert.Equal(3, json["level"]!.GetValue<int>());
        Assert.Equal(300, json["xp_next"]!.GetValue<int>());
    }

    [Fact]
    public void SkillsCommandListsCategoriesAndUnknownPathFails()
    {
        EntityID player = MakePlayer(1);
        ctx.registry!.AddComponent(player, new SkillHolderComponent());
        JsonObject doc = new()
        {
            ["skill_categories"] = new JsonObject
            {
                ["blade"] = new JsonObject { ["name"] = "Blade", ["description"] = "swords" }
            },
            ["skills"] = new JsonObject
            {
                ["poke"] = new JsonObject { ["name"] = "Precise Poke", ["category"] = "blade", ["type"] = "combat" }
            }
        };
        ctx.factories = new FactoryManager(ctx);
        ctx.factories.skills.LoadSkillsFromJson(doc);

        CommandRegistry registry = MakeRegistry();
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;
        registry.Execute(clientComp.client!, "skills");
        string sheet = DrainMessages(clientComp) + Drain(clientComp.client!);
        Assert.Contains("Blade", sheet);
        Assert.Contains("1 skill(s)", sheet);

        registry.Execute(clientComp.client!, "skills blade");
        string detail = DrainMessages(clientComp) + Drain(clientComp.client!);
        Assert.Contains("Precise Poke", detail);
        Assert.Contains("(untrained)", detail);

        registry.Execute(clientComp.client!, "skills nope");
        Assert.Contains("There is no path called 'nope'", DrainMessages(clientComp) + Drain(clientComp.client!));
    }

    [Fact]
    public void PrayAtShrineHealsThroughInteractableScript()
    {
        EntityID player = MakePlayer(1);
        EntityID shrine = ctx.registry!.CreateEntity();
        ctx.registry.AddComponent(shrine, new NameComponent("healing shrine"));
        ctx.registry.AddComponent(shrine, new InteractableComponent { interaction_type = "healing" });
        ctx.registry.AddComponent(shrine, new ScriptComponent());
        ((ScriptComponent)ctx.registry.GetComponent<ScriptComponent>(shrine)!).scripts_path["on_use"] = "healing_shrine";
        ctx.registry.AddComponent(shrine, new PositionComponent { roomId = 1, x = 1, y = 0 });

        CommandRegistry registry = MakeRegistry();
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;
        registry.Execute(clientComp.client!, "pray shrine");

        InteractionSystem interaction = new(ctx);
        interaction.run();

        StatComponent stats = ctx.registry.GetComponent<StatComponent>(player)!;
        Assert.True(stats.Health > 50, "shrine should heal the player");
        Assert.True(ctx.registry.HasComponent<VitalsChangedComponent>(player));
    }

    [Fact]
    public void SocialStubsEchoToTheSpeakerOnly()
    {
        EntityID player = MakePlayer(1);
        CommandRegistry registry = MakeRegistry();
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;

        registry.Execute(clientComp.client!, "say hello there");
        Assert.Contains("You say: \"hello there\"", Drain(clientComp.client!));

        registry.Execute(clientComp.client!, "shout loud");
        Assert.Contains("You shout: \"loud\"", Drain(clientComp.client!));

        registry.Execute(clientComp.client!, "emote waves");
        Assert.Contains("Tester waves", Drain(clientComp.client!));

        registry.Execute(clientComp.client!, "who");
        Assert.Contains("Not yet implemented", Drain(clientComp.client!));

        registry.Execute(clientComp.client!, "tell bob hi");
        Assert.Contains("Tell command not yet fully implemented.", Drain(clientComp.client!));

        registry.Execute(clientComp.client!, "stop");
        Assert.Contains("You aren't fighting.", Drain(clientComp.client!));
    }

    [Fact]
    public void SayApostropheAliasLowercased()
    {
        EntityID player = MakePlayer(1);
        CommandRegistry registry = MakeRegistry();
        ClientComponent clientComp = ctx.registry!.GetComponent<ClientComponent>(player)!;

        registry.Execute(clientComp.client!, "' quick words");
        Assert.Contains("You say: \"quick words\"", Drain(clientComp.client!));
    }
}
