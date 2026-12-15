using MudServer.Utils;

namespace MudServer.Tests;

public class EntityResolverTests
{
    private static EntityID Spawn(Registry r, string name, int x, int y, int roomId, bool carryInventory = false)
    {
        EntityID e = r.CreateEntity();
        r.AddComponent(e, new NameComponent(name));
        r.AddComponent(e, new PositionComponent { x = x, y = y, roomId = roomId });
        if (carryInventory)
        {
            r.AddComponent(e, new InventoryComponent());
        }
        return e;
    }

    private static List<string> Tokens(string s)
    {
        List<string> @out = new();
        string cur = "";
        foreach (char c in s)
        {
            if (c == ' ')
            {
                if (cur.Length > 0) { @out.Add(cur); cur = ""; }
            }
            else
            {
                cur += c;
            }
        }
        if (cur.Length > 0) @out.Add(cur);
        return @out;
    }

    [Fact]
    public void ExactSingleTokenMatchesOneEntity()
    {
        Registry r = new();
        EntityID sword = Spawn(r, "sword", 0, 0, 1);
        EntityResolver res = new(r);
        List<EntityID> hits = res.FindInRoom(1, Tokens("sword"));
        Assert.Single(hits);
        Assert.Equal(sword, hits[0]);
    }

    [Fact]
    public void MultiTokenInOrderMatches()
    {
        Registry r = new();
        EntityID rusty = Spawn(r, "rusty iron sword", 5, 5, 1);
        Spawn(r, "elven short sword", 6, 6, 1);
        EntityResolver res = new(r);
        List<EntityID> hits = res.FindInRoom(1, Tokens("rusty sword"));
        Assert.Single(hits);
        Assert.Equal(rusty, hits[0]);
    }

    [Fact]
    public void MultiTokenOutOfOrderDoesNotMatch()
    {
        Registry r = new();
        Spawn(r, "rusty iron sword", 0, 0, 1);
        EntityResolver res = new(r);
        List<EntityID> hits = res.FindInRoom(1, Tokens("sword rusty"));
        Assert.Empty(hits);
    }

    [Fact]
    public void OnlyEntitiesInTargetRoomAreReturned()
    {
        Registry r = new();
        EntityID here = Spawn(r, "sword", 0, 0, 1);
        Spawn(r, "sword", 0, 0, 2);
        EntityResolver res = new(r);
        List<EntityID> hits = res.FindInRoom(1, Tokens("sword"));
        Assert.Single(hits);
        Assert.Equal(here, hits[0]);
    }

    [Fact]
    public void ShapeAroundExcludesEntitiesTwoTilesAway()
    {
        Registry r = new();
        EntityID adjacent = Spawn(r, "sword", 1, 0, 1);
        Spawn(r, "sword", 5, 5, 1);
        EntityResolver res = new(r);
        List<EntityID> hits = res.FindByShape(1, 0, 0, Tokens("sword"), EntityResolver.ShapeAround());
        Assert.Single(hits);
        Assert.Equal(adjacent, hits[0]);
    }

    [Fact]
    public void ShapeAtTileMatchesOnlyTheExactTile()
    {
        Registry r = new();
        EntityID here = Spawn(r, "chest", 3, 3, 1);
        Spawn(r, "chest", 4, 3, 1);
        EntityResolver res = new(r);
        List<EntityID> hits = res.FindByShape(1, 3, 3, Tokens("chest"), EntityResolver.ShapeAtTile());
        Assert.Single(hits);
        Assert.Equal(here, hits[0]);
    }

    [Fact]
    public void ScanInShapeReturnsAllInShapeWithoutNameFilter()
    {
        Registry r = new();
        EntityID a = Spawn(r, "goblin", 1, 0, 1);
        EntityID b = Spawn(r, "chest", 0, 1, 1);
        Spawn(r, "dragon", 10, 10, 1);
        EntityResolver res = new(r);
        List<EntityID> hits = res.ScanInShape(1, 0, 0, EntityResolver.ShapeAround());
        Assert.Equal(2, hits.Count);
        Assert.Contains(a, hits);
        Assert.Contains(b, hits);
    }

    [Fact]
    public void InventoryHoldersAreExcludedFromLookups()
    {
        Registry r = new();
        Spawn(r, "sword", 0, 0, 1, true);
        EntityResolver res = new(r);
        List<EntityID> hits = res.FindInRoom(1, Tokens("sword"));
        Assert.Empty(hits);
    }
}
