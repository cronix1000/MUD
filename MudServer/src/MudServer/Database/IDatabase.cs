namespace MudServer.Database;

public interface IDatabase : IDisposable
{
    // Lifecycle
    bool Connect(string connectionString);
    void Disconnect();

    void BeginTransaction();
    void EndTransaction();

    // Gameplay Data
    bool SavePlayer(int playerEnt, GameContext ctx);
    bool LoadPlayer(string name, PlayerData outData);
    bool PlayerExists(string name);
    int CreatePlayerRow(string name, string passwordHash, string salt);

    // Password Management
    bool UpdatePassword(string name, string passwordHash, string salt);
    bool VerifyPassword(string name, string password);

    // World loading. Each loader returns a JSON value shaped to match the
    // legacy JSON files the factories were originally written against.
    bool LoadTerrain();
    JsonNode LoadItems(string worldId);
    JsonNode LoadMobs(string worldId);
    JsonNode LoadInteractables(string worldId);
    JsonNode LoadSkills(string worldId);
    JsonNode LoadLootTables(string worldId);
    JsonNode LoadDialogues(string worldId);
    JsonNode LoadRecipes(string worldId);
    JsonNode LoadFactions(string worldId);
    JsonNode LoadShopKeepers(string worldId);

    // Release bookkeeping (_meta._releases); null when no release has been recorded.
    (int version, string note)? LoadWorldVersion();

    int GetFactionStanding(int playerID, string factionId);
    bool SetFactionStanding(int playerID, string factionId, int value);

    // Region / room loading
    bool RegionExists(string worldId, string regionId);
    bool LoadRegionFloorSettings(string worldId, string regionId, JsonNode outSettings);
    List<int> LoadZoneIds(string worldId, string regionId);
    bool LoadZoneJson(string worldId, string regionId, int zoneId, JsonNode outZone);
    List<int> LoadRoomIds(string worldId, string regionId);
    bool LoadRoomJson(string worldId, string regionId, int roomId, JsonNode outRoom);
}
