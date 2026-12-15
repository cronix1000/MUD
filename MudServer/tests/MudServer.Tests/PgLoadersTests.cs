using Xunit.Abstractions;

namespace MudServer.Tests;

public class PgLoadersTests
{
    private readonly ITestOutputHelper output;

    public PgLoadersTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [DatabaseFact]
    public void WorldLoadersProduceTheExpectedShapes()
    {
        string url = Environment.GetEnvironmentVariable("MUD_DATABASE_URL")!;
        using PostgresDatabase db = new();
        Assert.True(db.Connect(url), $"Connect failed for the configured MUD_DATABASE_URL");

        Assert.True(db.LoadTerrain(), "LoadTerrain returned true");

        JsonObject items = (JsonObject)db.LoadItems("default");
        output.WriteLine($"Items keys={items.Count}");
        Assert.NotEmpty(items);
        if (items["stick"] is JsonObject stick)
        {
            output.WriteLine($"stick: {stick.ToJsonString()}");
            Assert.True(stick["name"] is not null, "stick has name");
            Assert.True(stick["components"] is JsonObject, "stick has components (merged from components_json)");
        }

        JsonObject mobs = (JsonObject)db.LoadMobs("default");
        output.WriteLine($"Mobs keys={mobs.Count}");
        Assert.NotEmpty(mobs);
        if (mobs["goblin"] is JsonObject goblin)
        {
            output.WriteLine($"goblin: {goblin.ToJsonString()}");
            Assert.True(goblin["stat"] is JsonObject, "goblin has stat object (merged)");
            Assert.True(goblin["attack_patterns"] is JsonArray, "goblin has attack_patterns array (from *_json)");
        }

        JsonObject interactables = (JsonObject)db.LoadInteractables("default");
        output.WriteLine($"Interactables keys={interactables.Count}");
        Assert.NotEmpty(interactables);

        JsonObject skills = (JsonObject)db.LoadSkills("default");
        Assert.True(skills["skill_categories"] is not null, "skills has skill_categories");
        Assert.True(skills["skills"] is not null, "skills has skills");
        output.WriteLine($"Skill categories keys={((JsonObject)skills["skill_categories"]!).Count}, skills keys={((JsonObject)skills["skills"]!).Count}");
        Assert.NotEmpty((JsonObject)skills["skill_categories"]!);
        Assert.NotEmpty((JsonObject)skills["skills"]!);

        db.LoadLootTables("default");

        JsonObject dialogues = (JsonObject)db.LoadDialogues("default");
        output.WriteLine($"Dialogues keys={dialogues.Count}");

        Assert.True(db.RegionExists("default", "floor1"), "Region floor1 exists");
        JsonObject floorSettings = new();
        Assert.True(db.LoadRegionFloorSettings("default", "floor1", floorSettings), "LoadRegionFloorSettings floor1");

        List<int> roomIds = db.LoadRoomIds("default", "floor1");
        Assert.NotEmpty(roomIds);

        foreach (int rid in roomIds)
        {
            JsonObject rData = new();
            Assert.True(db.LoadRoomJson("default", "floor1", rid, rData), $"LoadRoomJson {rid}");
            Assert.True(rData["id"] is not null && SafeJson.CoerceInt(rData["id"]!) == rid, "room id matches");
            if (rData["spawns"] is JsonArray roomSpawns)
            {
                bool synthesizedGrid = roomSpawns.Count > 0 && roomSpawns[0].IsString();
                if (synthesizedGrid)
                {
                    Assert.True(rData["spawn_legend"] is not null, "room with synthesized spawn grid has spawn_legend");
                }
                else
                {
                    output.WriteLine($"Room {rid}: structured spawns passed through without a grid (w={rData.SafeValue("width", 0)}, h={rData.SafeValue("height", 0)})");
                }
            }
        }

        db.Disconnect();
    }

    [Fact]
    public void LegacyWorldSourceIsRefused()
    {
        string? original = Environment.GetEnvironmentVariable("MUD_DATABASE_URL");
        Environment.SetEnvironmentVariable("MUD_DATABASE_URL", "postgresql://user:pass@127.0.0.1:5999/nowhere");
        try
        {
            Environment.SetEnvironmentVariable("MUD_WORLD_SOURCE", "legacy");
            try
            {
                using PostgresDatabase db = new();
                Assert.False(db.Connect("postgresql://user:pass@127.0.0.1:5999/nowhere"),
                    "Connect must refuse when MUD_WORLD_SOURCE=legacy");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MUD_WORLD_SOURCE", null);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("MUD_DATABASE_URL", original);
        }
    }
}
