using System.Text;
using NLua;
using MudServer.Scripting;
using Xunit;

namespace MudServer.Tests;

[Collection("lua-scripts")]
public class ScriptBindingsTests
{
    private sealed class Host : IDisposable
    {
        public GameContext ctx = new();
        public ScriptManager scripts = null!;
        public string originalDirectory = "";

        public void Dispose()
        {
            scripts.Dispose();
            Environment.CurrentDirectory = originalDirectory;
        }

        public static Host Boot()
        {
            Host host = new();
            host.originalDirectory = Environment.CurrentDirectory;
            Environment.CurrentDirectory = LuaScriptsFactAttribute.FindServerDirectory()!;
            host.ctx.registry = new Registry();
            host.ctx.eventBus = new EventBus();
            host.ctx.time = new TimeData();
            host.ctx.factories = new FactoryManager(host.ctx);
            host.ctx.combatSystem = new CombatSystem(host.ctx);
            host.scripts = new ScriptManager(host.ctx.registry);
            host.scripts.gameContext = host.ctx;
            host.scripts.init();
            host.scripts.load_all_scripts("scripts");
            return host;
        }
    }

    private static ClientConnection MakeClient()
    {
        return new ClientConnection { consoleAdmin = true, clientID = -1 };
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

    [LuaScriptsFact]
    public void StatsAdapterWritesThroughToLiveComponent()
    {
        using Host host = Host.Boot();
        EntityID id = host.ctx.registry!.CreateEntity();
        host.ctx.registry.AddComponent(id, new StatComponent { Health = 100, MaxHealth = 100, Mana = 50, MaxMana = 50, Strength = 10, Armour = 3 });

        host.scripts.lua.DoString($@"
            local s = get_stats({id})
            assert(s ~= nil, 'get_stats returned nil')
            s.Mana = s.Mana - 20
            s.hp = s.hp - 30
            s.strength = 99
            s.armour = 7
        ");

        StatComponent stats = host.ctx.registry.GetComponent<StatComponent>(id)!;
        Assert.Equal(30, stats.Mana);
        Assert.Equal(70, stats.Health);
        Assert.Equal(99, stats.Strength);
        Assert.Equal(7, stats.Armour);

        host.scripts.lua.DoString(@"
            local s = get_stats(999999)
            assert(s == nil, 'get_stats on missing entity should be nil')
        ");
    }

    [LuaScriptsFact]
    public void QuestFunctionsRoundTripFromLua()
    {
        using Host host = Host.Boot();
        EntityID id = host.ctx.registry!.CreateEntity();
        host.ctx.registry.AddComponent(id, new PlayerVariablesComponent());
        int accepts = 0, progress = 0, completes = 0;
        host.ctx.eventBus!.Subscribe(EventType.QuestAccept, _ => accepts++);
        host.ctx.eventBus.Subscribe(EventType.QuestObjectiveProgress, _ => progress++);
        host.ctx.eventBus.Subscribe(EventType.QuestComplete, _ => completes++);

        host.scripts.lua.DoString($@"
            assert(not World_IsQuestActive({id}, 'quest/newbie_move'), 'quest should start inactive')
            World_AcceptQuest({id}, 'quest/newbie_move')
            assert(World_IsQuestActive({id}, 'quest/newbie_move'), 'quest should be active')
            World_ProgressQuest({id}, 'quest/newbie_move', 'move', 1)
            World_ProgressQuest({id}, 'quest/newbie_move', 'move', 1)
            World_CompleteQuest({id}, 'quest/newbie_move')
            assert(not World_IsQuestActive({id}, 'quest/newbie_move'), 'completed quest is not active')
        ");

        Assert.Equal(1, accepts);
        Assert.Equal(2, progress);
        Assert.Equal(1, completes);
        Assert.True(host.scripts.IsQuestCompleted(id, "quest/newbie_move"));
        PlayerVariablesComponent vars = host.ctx.registry.GetComponent<PlayerVariablesComponent>(id)!;
        Assert.Equal("__completed__", vars.stringVars["quest/newbie_move"]);
    }

    [LuaScriptsFact]
    public void GoldBindingsRoundTripFromLua()
    {
        using Host host = Host.Boot();
        EntityID id = host.ctx.registry!.CreateEntity();
        host.ctx.registry.AddComponent(id, new PlayerVariablesComponent());

        host.scripts.lua.DoString($@"
            local g = World_AddGold({id}, 50, 'gold')
            assert(g == 50, 'AddGold should return the new total')
            assert(World_GetGold({id}, 'gold') == 50, 'GetGold mismatch')
            local b = World_AddGold({id}, 200, 'bank')
            assert(b == 200, 'bank slot should be independent')
            assert(World_GetGold({id}, 'gold') == 50, 'gold unchanged by bank deposit')
            local clamped = World_AddGold({id}, -500, 'gold')
            assert(clamped == 0, 'gold clamps at zero')
        ");

        PlayerVariablesComponent vars = host.ctx.registry.GetComponent<PlayerVariablesComponent>(id)!;
        Assert.Equal(0, vars.intVars["gold"]);
        Assert.Equal(200, vars.intVars["bank"]);
    }

    [LuaScriptsFact]
    public void MagicStateBindingsRoundTripFromLua()
    {
        using Host host = Host.Boot();
        EntityID id = host.ctx.registry!.CreateEntity();
        host.ctx.registry.AddComponent(id, new PlayerVariablesComponent());

        host.scripts.lua.DoString($@"
            local m = magic_get_known({id})
            assert(m.v == 2, 'magic doc should be v2')
            m = learn_magic({id}, 'test_circle')
            assert(m.known.test_circle == true, 'learn_magic should mark known')
            magic_set_state({id}, {{ v = 2, known = {{ test_circle = true }}, trees = {{}}, slots = {{}}, practice = {{}} }})
            local m2 = magic_get_known({id})
            assert(m2.known.test_circle == true, 'set_state then get_known should preserve')
        ");

        PlayerVariablesComponent vars = host.ctx.registry.GetComponent<PlayerVariablesComponent>(id)!;
        Assert.Contains("test_circle", vars.stringVars["magic"]);
    }

    [LuaScriptsFact]
    public void SubscribeAndDispatchDeliversTableData()
    {
        using Host host = Host.Boot();
        host.scripts.lua.DoString(@"
            got = nil
            subscribe('TestEvent', function(data)
                got = data.field .. tostring(data.num)
            end)
        ");

        LuaTable table = host.scripts.NewTable();
        table["field"] = "hi";
        table["num"] = 42;
        host.scripts.dispatch_event("TestEvent", table);

        Assert.Equal("hi42", (string)host.scripts.lua["got"]);
    }

    [LuaScriptsFact]
    public void SkillXpBindingsLevelUpThroughGetMastery()
    {
        using Host host = Host.Boot();
        JsonObject doc = new()
        {
            ["skill_categories"] = new JsonObject(),
            ["skills"] = new JsonObject
            {
                ["poke"] = new JsonObject
                {
                    ["name"] = "Precise Poke",
                    ["type"] = "combat",
                    ["script"] = "skills/Combat/blades"
                }
            }
        };
        host.ctx.factories!.skills.LoadSkillsFromJson(doc);

        EntityID id = host.ctx.registry!.CreateEntity();
        host.ctx.registry.AddComponent(id, new PlayerVariablesComponent());
        host.ctx.registry.AddComponent(id, new SkillHolderComponent());
        host.ctx.registry.AddComponent(id, new StatComponent());

        host.scripts.lua.DoString($@"
            assert(get_mastery({id}, 'poke') == 1, 'unknown skill mastery defaults to 1')
            assert(grant_skill_xp({id}, 'poke', 150) == true, 'grant_skill_xp should find the skill')
            assert(grant_skill_xp({id}, 'no_such_skill', 10) == false, 'unknown key must fail')
            assert(get_mastery({id}, 'poke') == 2, '150 xp should reach level 2')
        ");

        SkillHolderComponent holder = host.ctx.registry.GetComponent<SkillHolderComponent>(id)!;
        int pokeEntity = host.ctx.factories.skills.GetSkillID("poke");
        Assert.Equal(2, holder.GetMastery(pokeEntity));
    }

    [LuaScriptsFact]
    public void ExecuteSkillScriptRunsBladeSlash()
    {
        using Host host = Host.Boot();
        EntityID id = host.ctx.registry!.CreateEntity();
        host.ctx.registry.AddComponent(id, new PlayerVariablesComponent());
        host.ctx.registry.AddComponent(id, new SkillHolderComponent());

        SkillResult result = host.scripts.ExecuteSkillScript("slash", new SkillContext
        {
            sourceID = id,
            targetID = -1,
            skillID = 0,
            masteryLevel = 1,
            basePower = 10
        });

        Assert.True(result.success);
        Assert.Equal("attack", result.actionType);
        Assert.Equal("slash", result.dataString);
        Assert.Equal("slashing", result.damageType);
        Assert.Equal(1.2f, result.magnitude);
    }

    [LuaScriptsFact]
    public void ExecuteInteractableScriptHealsShrineOnUse()
    {
        using Host host = Host.Boot();
        EntityID user = host.ctx.registry!.CreateEntity();

        InteractableResult result = host.scripts.ExecuteInteractableScript("healing_shrine", "on_use", new InteractableContext
        {
            interactableID = 1,
            userID = user,
            roomID = 1,
            x = 0,
            y = 0,
            action = "pray",
            parameters = ""
        });

        Assert.True(result.success);
        Assert.Contains(user.ToString(), result.eventParams[0]);
        Assert.Equal("25", result.eventParams[1]);

        InteractableResult closed = host.scripts.ExecuteInteractableScript("healing_shrine", "on_use", new InteractableContext
        {
            interactableID = 1,
            userID = user,
            roomID = 1,
            x = 0,
            y = 0,
            action = "close",
            parameters = ""
        });
        Assert.False(closed.success);
    }

    [LuaScriptsFact]
    public void ItemScriptContextSlotMarshalsAsNumberLikeSol2()
    {
        using Host host = Host.Boot();

        host.scripts.lua.DoString("probe_slot = nil; function probe_item(ctx) probe_slot = ctx.slot end");
        host.scripts.lua.GetFunction("probe_item")!.Call(new ItemScriptContext
        {
            userID = 1,
            itemID = 2,
            slot = 4,
            itemTemplateID = "ring",
            roomID = 1,
            x = 0,
            y = 0
        });
        Assert.Equal(4.0, Convert.ToDouble(host.scripts.lua["probe_slot"]));

        // sol2 pushes the EquipmentSlot enum as a number, so example_ring takes the
        // else branch, string.find coerces that number and finds no "Finger", and the
        // ring never warms. A string-marshaled enum would flip the warm message on.
        EntityID user = host.ctx.registry!.CreateEntity();
        ClientConnection client = MakeClient();
        host.ctx.registry.AddComponent(user, new ClientComponent { client = client });

        ItemScriptResult result = host.scripts.ExecuteItemScript("example_ring", "on_execute", new ItemScriptContext
        {
            userID = user,
            itemID = 2,
            slot = 4,
            itemTemplateID = "ring",
            roomID = 1,
            x = 0,
            y = 0
        });

        Assert.True(result.success);
        Assert.False(result.cancelEquip);
        Assert.Equal("The ring settles into place.", result.message);
        Assert.DoesNotContain("warms on your finger", Drain(client));
    }

    [LuaScriptsFact]
    public void CastParseAndGrimoireReachTheCircleState()
    {
        using Host host = Host.Boot();
        EntityID id = host.ctx.registry!.CreateEntity();
        ClientConnection client = MakeClient();
        host.ctx.registry.AddComponent(id, new ClientComponent { client = client });
        host.ctx.registry.AddComponent(id, new PlayerVariablesComponent());

        LuaTable invocation = host.scripts.ParseInvocation(id, new List<string> { "gibberish", "words" });
        Assert.NotNull(invocation["error"]);

        Assert.True(host.scripts.ShowGrimoire(id));
        string grimoire = Drain(client);
        Assert.True(grimoire.Length > 0, "show_grimoire should print the spellbook");

        bool cast = host.scripts.ExecuteCast(id, -1, "definitely not a real incantation");
        Assert.False(cast);
    }

    [LuaScriptsFact]
    public void DealSpellDamageBindingHurtsTheTarget()
    {
        using Host host = Host.Boot();
        EntityID source = host.ctx.registry!.CreateEntity();
        EntityID target = host.ctx.registry.CreateEntity();
        host.ctx.registry.AddComponent(source, new StatComponent { Health = 100, MaxHealth = 100, MagicPower = 30 });
        host.ctx.registry.AddComponent(target, new StatComponent { Health = 100, MaxHealth = 100, MagicDefense = 0 });
        ClientConnection sourceClient = MakeClient();
        host.ctx.registry.AddComponent(source, new ClientComponent { client = sourceClient });

        host.scripts.lua.DoString($@"
            deal_spell_damage({source}, {target}, 1.0, 'Heat', 'scorches')
        ");

        StatComponent targetStats = host.ctx.registry.GetComponent<StatComponent>(target)!;
        Assert.True(targetStats.Health < 100, "target should have taken damage");
        Assert.True(targetStats.Health > 0, "a 30-power hit should not kill from 100");
        Assert.True(host.ctx.registry.HasComponent<VitalsChangedComponent>(target));
        ClientComponent sourceComp = host.ctx.registry.GetComponent<ClientComponent>(source)!;
        Assert.True(sourceComp.HasPendingMessages());
        Assert.Equal("combat_hit", sourceComp.messageQueue[0].type);
    }

    [LuaScriptsFact]
    public void MessagingBindingsSendPromptAndRoomExcept()
    {
        using Host host = Host.Boot();
        EntityID speaker = host.ctx.registry!.CreateEntity();
        EntityID other = host.ctx.registry.CreateEntity();
        host.ctx.registry.AddComponent(speaker, new NameComponent("Tyros"));
        host.ctx.registry.AddComponent(other, new NameComponent("Onlooker"));
        host.ctx.registry.AddComponent(speaker, new PositionComponent { x = 0, y = 0, roomId = 1 });
        host.ctx.registry.AddComponent(other, new PositionComponent { x = 1, y = 0, roomId = 1 });
        ClientConnection speakerClient = MakeClient();
        ClientConnection otherClient = MakeClient();
        host.ctx.registry.AddComponent(speaker, new ClientComponent { client = speakerClient });
        host.ctx.registry.AddComponent(other, new ClientComponent { client = otherClient });
        host.ctx.registry.AddComponent(speaker, new StatComponent { Health = 10, MaxHealth = 20, Mana = 5, MaxMana = 5 });

        host.scripts.lua.DoString($@"
            send_to_char({speaker}, '&Ghello&W')
        ");
        Assert.Contains("\x1b[92mhello\x1b[97m", Drain(speakerClient));

        host.scripts.lua.DoString($@"
            send_prompt({speaker})
        ");
        Assert.Contains("[\x1b[92m10/20 hp", Drain(speakerClient));

        host.scripts.lua.DoString($@"
            send_to_room_except({speaker}, '%s waves goodbye.')
        ");
        Assert.DoesNotContain("waves goodbye", Drain(speakerClient));
        Assert.Contains("Tyros waves goodbye.", Drain(otherClient));
    }

    [LuaScriptsFact]
    public void MiscBindingsServerTimeRoomIdAndMarkDirty()
    {
        using Host host = Host.Boot();
        host.ctx.time!.globalTime = 123.5;
        EntityID id = host.ctx.registry!.CreateEntity();
        host.ctx.registry.AddComponent(id, new PositionComponent { x = 0, y = 0, roomId = 7 });

        host.scripts.lua.DoString($@"
            local t = server_time()
            assert(t == 123.5, 'server_time should read game time')
            assert(get_room_id({id}) == 7, 'get_room_id should read the position')
            assert(get_room_id(999999) == -1, 'missing position reads -1')
            mark_dirty({id})
        ");

        Assert.True(host.ctx.registry.HasComponent<PlayerDirtyComponent>(id));
    }

    [LuaScriptsFact]
    public void ExecuteHookRunsGlobalFunctions()
    {
        using Host host = Host.Boot();
        host.scripts.lua.DoString("hook_ran = false; function test_hook() hook_ran = true end");
        host.scripts.execute_hook("test_hook");
        Assert.True((bool)host.scripts.lua["hook_ran"]);

        host.scripts.execute_hook("never_defined");
        host.scripts.execute_hook("");
    }
}
