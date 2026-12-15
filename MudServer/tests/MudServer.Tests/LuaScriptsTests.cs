using System.Text;
using NLua;

namespace MudServer.Tests;

[Collection("lua-scripts")]
public class LuaScriptsTests
{
    private sealed class Stats
    {
        public int hp;
        public int strength;
        public int armour;
        public int Mana;
    }

    public static TheoryData<string, string> ScriptPaths
    {
        get
        {
            TheoryData<string, string> data = new();
            string? serverDirectory = LuaScriptsFactAttribute.FindServerDirectory();
            if (serverDirectory is not null)
            {
                string scriptsRoot = Path.Combine(serverDirectory, "scripts");
                foreach (string script in Directory.GetFiles(scriptsRoot, "*.lua", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                {
                    data.Add(Path.GetRelativePath(scriptsRoot, script), script);
                }
            }
            return data;
        }
    }

    private static void InServerDirectory(Action body)
    {
        string currentDirectory = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = LuaScriptsFactAttribute.FindServerDirectory()!;
            body();
        }
        finally
        {
            Environment.CurrentDirectory = currentDirectory;
        }
    }

    private static void WithRestrictedState(Action<Lua> body)
    {
        using Lua lua = new();
        lua.State.Encoding = Encoding.UTF8;
        lua.DoString("os, io, debug, coroutine, utf8 = nil, nil, nil, nil, nil");
        lua.DoString("package.loaded.os, package.loaded.io, package.loaded.debug, package.loaded.coroutine, package.loaded.utf8 = nil, nil, nil, nil, nil");
        body(lua);
    }

    private static List<string> ReadStringArray(LuaTable table)
    {
        List<string> values = new();
        for (int i = 1; table[i] != null; i++)
        {
            values.Add((string)table[i]);
        }
        return values;
    }

    [Theory]
    [MemberData(nameof(ScriptPaths))]
    public void EveryScriptCompiles(string relativePath, string script)
    {
        string? failure = null;

        WithRestrictedState(lua => failure = Record.Exception(() => lua.LoadFile(script))?.ToString());

        Assert.True(failure is null, $"{relativePath}: {failure}");
    }

    [LuaScriptsFact]
    public void MasterFileLoadsWithOnlyTheLibrariesTheCppHostOpens()
    {
        List<string> subscriptions = new();

        InServerDirectory(() => WithRestrictedState(lua =>
        {
            lua["subscribe"] = (Action<string, LuaFunction>)((eventName, callback) => subscriptions.Add(eventName));

            lua.DoFile("scripts/master_file.lua");

            Assert.Null(lua["os"]);
            Assert.Null(lua["io"]);
            Assert.Null(lua["debug"]);
            Assert.NotNull(lua["skills"]);
            Assert.NotNull(lua["mobs"]);
            Assert.NotNull(lua["Circle"]);
        }));

        Assert.Contains("RoomEntered", subscriptions);
        Assert.Contains("QuestComplete", subscriptions);
    }

    [LuaScriptsFact]
    public void SkillOnExecuteRoundTripsTablesAndBindings()
    {
        double actualMagnitude = 0;
        List<string> actualTags = new();
        int masteryQueryCount = 0;

        InServerDirectory(() => WithRestrictedState(lua =>
        {
            lua["subscribe"] = (Action<string, LuaFunction>)((eventName, callback) => { });
            lua["get_mastery"] = (Func<int, string, int>)((playerId, skillKey) =>
            {
                masteryQueryCount++;
                return int.MaxValue;
            });

            lua.DoFile("scripts/master_file.lua");

            lua.NewTable("ctxTable");
            lua["ctxTable.sourceID"] = 1;
            lua["ctxTable.targetID"] = 2;
            lua["ctxTable.skillID"] = 3;
            lua["ctxTable.masteryLevel"] = 60;
            lua["ctxTable.basePower"] = 12.5;

            LuaTable skillTable = (LuaTable)((LuaTable)lua["skills"])["slash"];
            LuaTable data = (LuaTable)skillTable["data"];
            LuaTable synergies = (LuaTable)data["synergies"];

            List<string> expectedTags = new();
            double expectedMagnitude = Convert.ToDouble(data["multiplier"]);
            int synergyCount = 0;
            while (synergies[synergyCount + 1] is LuaTable synergy)
            {
                string type = (string)synergy["type"];
                if (type == "buff_dmg") expectedMagnitude *= Convert.ToDouble(synergy["amount"]);
                if (type == "add_tag") expectedTags.Add((string)synergy["tag"]);
                synergyCount++;
            }

            LuaFunction onExecute = (LuaFunction)skillTable["on_execute"];

            object[] result = onExecute.Call(skillTable, lua.GetTable("ctxTable"));

            LuaTable res = Assert.IsType<LuaTable>(result[0]);
            Assert.True((bool)res["success"]);
            Assert.Equal("attack", (string)res["actionType"]);
            actualMagnitude = Convert.ToDouble(res["magnitude"]);
            Assert.False(string.IsNullOrEmpty(Assert.IsType<string>(res["damageType"])));
            Assert.False(string.IsNullOrEmpty(Assert.IsType<string>(res["dataString"])));
            actualTags = ReadStringArray((LuaTable)res["addedTags"]);
            Assert.Equal(synergyCount, masteryQueryCount);
        }));

        Assert.Equal(1.8, actualMagnitude, 9);
        Assert.Equal(new[] { "stun" }, actualTags);
    }

    [LuaScriptsFact]
    public void LuaReadsAndWritesFieldsOnAnExposedObject()
    {
        Stats stats = new() { hp = 100, strength = 10, armour = 5, Mana = 50 };
        long sum = 0;

        WithRestrictedState(lua =>
        {
            lua["stats"] = stats;

            object[] result = lua.DoString("stats.hp = stats.hp - 5; return stats.Mana + stats.strength + stats.armour, stats.hp");

            sum = Convert.ToInt64(result[0]);
        });

        Assert.Equal(65L, sum);
        Assert.Equal(95, stats.hp);
    }
}
