using MudServer.Scripting;
using MudServer.Systems;
using Xunit;
using Xunit.Abstractions;

namespace MudServer.Tests;

// Port of tests/test_skill_verbs.cpp.
[Collection("lua-scripts")]
public class SkillVerbTests : IDisposable
{
    private readonly GameContext ctx;
    private readonly CommandRegistry commands;
    private readonly TargetingSystem targeting;
    private readonly SkillFactory skills;
    private readonly ScriptManager scripts;
    private readonly string originalDirectory;
    private readonly ITestOutputHelper output;

    public SkillVerbTests(ITestOutputHelper output)
    {
        this.output = output;
        originalDirectory = Environment.CurrentDirectory;
        Environment.CurrentDirectory = LuaScriptsFactAttribute.FindServerDirectory()!;
        ctx = new GameContext();
        ctx.registry = new Registry();
        ctx.eventBus = new EventBus();
        ctx.time = new TimeData();
        ctx.entityFind = new EntityResolver(ctx.registry);
        scripts = new ScriptManager(ctx.registry);
        scripts.gameContext = ctx;
        scripts.init();
        scripts.load_all_scripts("scripts");
        ctx.scripts = scripts;
        commands = new CommandRegistry(ctx);
        targeting = new TargetingSystem(ctx);
        skills = new SkillFactory(ctx);
        ctx.factories = new FactoryManager(ctx);
    }

    public void Dispose()
    {
        scripts.Dispose();
        Environment.CurrentDirectory = originalDirectory;
    }

    private sealed class Player
    {
        public ClientConnection conn = null!;
        public EntityID id;
    }

    private void LoadSkills(JsonObject docs)
    {
        skills.LoadSkillsFromJson(new JsonObject { ["skills"] = docs });
    }

    private EntityID SkillWithVerb(string verb)
    {
        foreach (EntityID entity in ctx.registry!.view<SkillDefinitionComponent>())
        {
            SkillDefinitionComponent? definition = ctx.registry.GetComponent<SkillDefinitionComponent>(entity);
            if (definition is not null && definition.verb == verb) return entity;
        }
        return -1;
    }

    private Player AddPlayer(int x, int y, bool canUseSkills = true)
    {
        Player p = new();
        p.conn = new ClientConnection { clientID = -1 };
        p.id = ctx.registry!.CreateEntity();
        if (canUseSkills)
        {
            ctx.registry.AddComponent(p.id, new PermissionComponent(10));
            ctx.registry.AddComponent(p.id, new SkillHolderComponent());
        }
        ctx.registry.AddComponent(p.id, new PositionComponent { x = x, y = y, roomId = 1 });
        ctx.registry.AddComponent(p.id, new ClientComponent { client = p.conn });
        p.conn.playerEntityID = p.id;
        return p;
    }

    private EntityID AddThing(string name, int x, int y)
    {
        EntityID id = ctx.registry!.CreateEntity();
        ctx.registry.AddComponent(id, new NameComponent(name));
        ctx.registry.AddComponent(id, new PositionComponent { x = x, y = y, roomId = 1 });
        return id;
    }

    private void Grant(Player p, string verb, EntityID skill)
    {
        ctx.registry!.GetComponent<SkillHolderComponent>(p.id)!.skillAliases[verb] = skill;
    }

    private static string Drain(ClientConnection conn)
    {
        System.Text.StringBuilder sb = new();
        while (conn.outbound.TryPop(out OutboundPacket? pkt))
        {
            sb.Append(System.Text.Encoding.UTF8.GetString(pkt.data));
        }
        return sb.ToString();
    }

    private string Type(Player p, params string[] words)
    {
        commands.ExecuteSingle(p.conn, new List<string>(words));
        return Drain(p.conn) + DrainMessages(p.id);
    }

    private string DrainMessages(EntityID entity)
    {
        System.Text.StringBuilder sb = new();
        ClientComponent? client = ctx.registry!.GetComponent<ClientComponent>(entity);
        if (client is not null)
        {
            foreach (GameMessage msg in client.messageQueue) sb.Append(msg.consoleText);
            client.ClearMessageQueue();
        }
        return sb.ToString();
    }

    private string Resolve()
    {
        targeting.Run(0.016f);
        string @out = "";
        foreach (EntityID entity in ctx.registry!.view<ClientComponent>())
        {
            @out += DrainMessages(entity);
        }
        return @out;
    }

    private TargetingIntentComponent? PendingIntent(Player p)
    {
        return ctx.registry!.GetComponent<TargetingIntentComponent>(p.id);
    }

    private SkillIntentComponent? QueuedSkill(Player p)
    {
        return ctx.registry!.GetComponent<SkillIntentComponent>(p.id);
    }

    [Fact]
    public void HasCommandBehavesLikeTheCppTrie()
    {
        Assert.False(commands.HasCommand("dig"));
        commands.Register("dig", (c, p, g) => CommandResult.Success(), PermissionLevel.Player);
        Assert.True(commands.HasCommand("dig"));
        Assert.True(commands.HasCommand("DIG"));
        Assert.False(commands.HasCommand("dig deeper"));
        commands.Register("dig deeper", (c, p, g) => CommandResult.Success(), PermissionLevel.Player);
        Assert.True(commands.HasCommand("dig deeper") && commands.HasCommand("dig"));
        Assert.False(commands.HasCommand(""));
        Assert.False(commands.HasCommand("   "));
        Assert.False(commands.HasCommand("no such command"));
    }

    [Fact]
    public void BootPassRegistersEachSkillVerb()
    {
        LoadSkills(new JsonObject
        {
            ["chopping"] = new JsonObject { ["name"] = "Chop", ["command"] = "Chop" },
            ["mining"] = new JsonObject { ["name"] = "Mine", ["command"] = "mine" },
            ["excavating"] = new JsonObject { ["name"] = "Excavate", ["command"] = "" },
            ["bare"] = new JsonObject { ["name"] = "Bare" },
        });
        Assert.True(SkillWithVerb("chop") != -1);
        Assert.False(commands.HasCommand("chop") || commands.HasCommand("mine"));
        AbilityCommandHandler.RegisterSkillVerbs(commands, ctx);
        Assert.True(commands.HasCommand("chop") && commands.HasCommand("mine"));
        Assert.False(commands.HasCommand(""));
        Assert.True(commands.HasCommand("bare"));
    }

    [Fact]
    public void VerbRoutingTargetsAndDisambiguation()
    {
        LoadSkills(new JsonObject
        {
            ["chopping"] = new JsonObject { ["command"] = "chop" },
        });
        AbilityCommandHandler.RegisterSkillVerbs(commands, ctx);
        EntityID chopSkill = SkillWithVerb("chop");

        Player woodcutter = AddPlayer(0, 0);
        Player bystander = AddPlayer(5, 5);
        Player guest = AddPlayer(9, 9, false);
        Grant(woodcutter, "chop", chopSkill);

        Type(woodcutter, "chop", "oak", "tree");
        TargetingIntentComponent? pending = PendingIntent(woodcutter);
        Assert.NotNull(pending);
        Assert.Equal(chopSkill, pending!.skillID);
        Assert.Equal("oak tree", pending.targetName);
        Assert.Equal(0, pending.targetIndex);
        Assert.Equal("chop", pending.verb);
        Assert.Equal(new List<string> { "oak", "tree" }, pending.queryTokens);

        Assert.Equal("What do you want to chop?\r\n", Type(woodcutter, "chop"));
        Assert.NotNull(PendingIntent(woodcutter));

        Assert.Equal("You don't know how to chop.\r\n", Type(bystander, "chop", "oak"));
        Assert.Null(PendingIntent(bystander));

        Assert.Equal("You don't have permission to use that command.\r\n", Type(guest, "chop", "oak"));

        Type(woodcutter, "chop", "2");
        pending = PendingIntent(woodcutter);
        Assert.NotNull(pending);
        Assert.Equal("2", pending!.targetName);
        Assert.Equal(0, pending.targetIndex);

        ctx.registry!.RemoveComponent<TargetingIntentComponent>(woodcutter.id);
        EntityID oakA = AddThing("oak tree", 1, 0);
        EntityID oakB = AddThing("oak tree", -1, 0);
        EntityID pine = AddThing("pine tree", 0, 1);

        Assert.Equal("", Type(woodcutter, "chop", "pine"));
        Resolve();
        SkillIntentComponent? skill = QueuedSkill(woodcutter);
        Assert.NotNull(skill);
        Assert.Equal(chopSkill, skill!.skillId);
        Assert.Equal(pine, skill.targetId);
        Assert.Null(PendingIntent(woodcutter));
        ctx.registry.RemoveComponent<SkillIntentComponent>(woodcutter.id);

        Type(woodcutter, "chop", "oak");
        Assert.Contains("Type 'chop oak <number>' to select.", Resolve());
        Type(woodcutter, "chop", "oak", "2");
        Resolve();
        skill = QueuedSkill(woodcutter);
        Assert.NotNull(skill);
        Assert.Equal(oakB, skill!.targetId);
        Assert.NotEqual(oakA, oakB);
        ctx.registry.RemoveComponent<SkillIntentComponent>(woodcutter.id);

        Type(woodcutter, "chop", "dragon");
        Assert.Equal("You don't see any 'dragon' here.", Resolve());
        Assert.Null(PendingIntent(woodcutter));

        CombatCommandHandler.RegisterAll(commands);
        Type(woodcutter, "attack", "oak");
        Assert.Contains("Type 'attack oak <number>' to select.", Resolve());
    }

    [Fact]
    public void SharedVerbRoutesEachPlayerToTheirOwnSkill()
    {
        LoadSkills(new JsonObject
        {
            ["stab_dagger"] = new JsonObject { ["command"] = "stab" },
            ["stab_spear"] = new JsonObject { ["command"] = "stab" },
        });
        AbilityCommandHandler.RegisterSkillVerbs(commands, ctx);
        EntityID dagger = SkillWithVerb("stab");
        EntityID spear = dagger + 1;

        Player knife = AddPlayer(0, 0);
        Player pikeman = AddPlayer(5, 5);
        Grant(knife, "stab", dagger);
        Grant(pikeman, "stab", spear);

        Type(knife, "stab", "rat");
        Type(pikeman, "stab", "rat");
        TargetingIntentComponent? knifeIntent = PendingIntent(knife);
        TargetingIntentComponent? pikeIntent = PendingIntent(pikeman);
        Assert.NotNull(knifeIntent);
        Assert.NotNull(pikeIntent);
        Assert.NotEqual(knifeIntent!.skillID, pikeIntent!.skillID);
        Assert.Equal(dagger, knifeIntent.skillID);
        Assert.Equal(spear, pikeIntent.skillID);
    }

    [Fact]
    public void SkillVerbCollidingWithCommandLeavesCommandAlone()
    {
        commands.Register("dig", (c, p, g) => CommandResult.Failure("tunnel"), PermissionLevel.Player);
        LoadSkills(new JsonObject
        {
            ["excavating"] = new JsonObject { ["command"] = "dig" },
        });
        AbilityCommandHandler.RegisterSkillVerbs(commands, ctx);
        Player digger = AddPlayer(0, 0);
        Assert.Equal("tunnel\r\n", Type(digger, "dig", "north"));
    }
}
