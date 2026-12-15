namespace MudServer.World;

public sealed class TerrainDef
{
    public char symbol;
    public string name = "";
    public string color = "";
    public string description = "";
    public string bg_color = "";
    public bool blocks_move = false;
    public bool blocks_sight = false;
    public int move_cost = 1;

    public TerrainDef()
    {
    }

    public TerrainDef(char symbol, string name, string color, string description,
        bool blocks_move = false, bool blocks_sight = false, int move_cost = 1)
    {
        this.symbol = symbol;
        this.name = name;
        this.color = color;
        this.description = description;
        this.blocks_move = blocks_move;
        this.blocks_sight = blocks_sight;
        this.move_cost = move_cost;
    }
}

public static class TerrainDefs
{
    public static readonly TerrainDef VOID_TERRAIN = new(' ', "Void", "&x", "Empty void space", true, true, 999);
    public static readonly SortedDictionary<char, TerrainDef> globalTerrain = new();
    public static readonly Dictionary<string, SortedDictionary<char, TerrainDef>> regionTerrain = new();

    // Resolves a terrain symbol against the per-region palette, falling back to
    // the global palette, then to '.' (floor), then to VOID_TERRAIN. Pass null
    // or empty regionId to use global only.
    public static TerrainDef GetTerrainFor(char symbol, string? regionId)
    {
        if (!string.IsNullOrEmpty(regionId)
            && regionTerrain.TryGetValue(regionId, out SortedDictionary<char, TerrainDef>? palette)
            && palette.TryGetValue(symbol, out TerrainDef? regional))
        {
            return regional;
        }
        if (globalTerrain.TryGetValue(symbol, out TerrainDef? global))
        {
            return global;
        }
        if (globalTerrain.TryGetValue('.', out TerrainDef? floor))
        {
            return floor;
        }
        return VOID_TERRAIN;
    }
}
