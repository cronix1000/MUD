namespace MudServer.World;

public sealed class RoomExit
{
    public Direction direction;
    public int targetRoomId;
    public int destX = -1;
    public int destY = -1;
    public bool isPortal = false;
    public bool isOneWay = false;
    public string portalName = "";
    public bool autoTrigger = true;
}

public sealed class RoomExitsComponent
{
    public Dictionary<Direction, RoomExit> exits = new();

    public bool HasExit(Direction dir)
    {
        return exits.ContainsKey(dir);
    }

    public RoomExit? GetExit(Direction dir)
    {
        if (exits.TryGetValue(dir, out RoomExit? exit))
        {
            return exit;
        }
        return null;
    }
}

public sealed class RoomIdentityComponent
{
    public int roomId;
    public string name = "";
    public string description = "";
    public string regionId = "";
    public bool isInstance = false;
    public int templateId = -1;
    public int zoneId = 0;
    public string zoneName = "";
}

public sealed class RoomLayoutComponent
{
    public int width = 0;
    public int height = 0;
    public int[] terrainGrid = Array.Empty<int>();
    public Dictionary<char, int> localTerrain = new();

    public int GetTerrain(int x, int y)
    {
        if (!IsValidCoord(x, y)) return -1;
        return terrainGrid[y * width + x];
    }

    public bool IsValidCoord(int x, int y)
    {
        return x >= 0 && x < width && y >= 0 && y < height;
    }

    public bool IsWall(int x, int y)
    {
        int terrain = GetTerrain(x, y);
        return terrain < 0;
    }

    public void SetTerrain(int x, int y, int terrainId)
    {
        if (IsValidCoord(x, y))
        {
            terrainGrid[y * width + x] = terrainId;
        }
    }
}

public sealed class RoomSpawnComponent
{
    public int spawnX = 0;
    public int spawnY = 0;
}

public sealed class RoomRulesComponent
{
    public bool allowDrop = true;
    public bool allowPickup = true;
    public int maxItemsOnGround = -1;
}
