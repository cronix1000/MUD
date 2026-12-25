namespace MudServer.Utils;

public sealed class EntityResolver
{
    public delegate bool Shape(int dx, int dy);

    private static readonly HashSet<string> kStopWords = new() { "a", "the", "an", "of" };

    private readonly Registry? registry_;

    public EntityResolver(Registry? registry)
    {
        registry_ = registry;
    }

    private static List<string> Normalize(List<string> raw)
    {
        List<string> @out = new(raw.Count);
        foreach (string t in raw)
        {
            string lower = TextHelperFunctions.ToLower(t);
            if (lower.Length == 0)
                continue;
            if (kStopWords.Contains(lower))
                continue;
            @out.Add(lower);
        }
        return @out;
    }

    public static Shape ShapeAtTile()
    {
        return (dx, dy) => dx == 0 && dy == 0;
    }

    public static Shape ShapeAround()
    {
        return (dx, dy) => Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1;
    }

    public static Shape ShapeRay(int directionX, int directionY, int maxLength)
    {
        return (dx, dy) =>
        {
            if (maxLength <= 0)
                return false;
            if (directionX == 0 && directionY == 0)
                return false;
            if (directionX != 0 && directionY != 0)
            {
                if (Math.Abs(dx) != Math.Abs(dy))
                    return false;
                if (directionX > 0 && dx <= 0)
                    return false;
                if (directionX < 0 && dx >= 0)
                    return false;
                if (directionY > 0 && dy <= 0)
                    return false;
                if (directionY < 0 && dy >= 0)
                    return false;
                int steps = Math.Abs(dx);
                return steps >= 1 && steps <= maxLength;
            }
            if (directionX != 0)
            {
                if (dy != 0)
                    return false;
                if (directionX > 0 && dx <= 0)
                    return false;
                if (directionX < 0 && dx >= 0)
                    return false;
                return Math.Abs(dx) >= 1 && Math.Abs(dx) <= maxLength;
            }
            if (dx != 0)
                return false;
            if (directionY > 0 && dy <= 0)
                return false;
            if (directionY < 0 && dy >= 0)
                return false;
            return Math.Abs(dy) >= 1 && Math.Abs(dy) <= maxLength;
        };
    }

    public List<EntityID> FindInRoom(int roomId, List<string> queryTokens)
    {
        return FindByShape(roomId, 0, 0, queryTokens, (dx, dy) => true);
    }

    public List<EntityID> FindByShape(
        int roomId,
        int centerX,
        int centerY,
        List<string> queryTokens,
        Shape shape
    )
    {
        if (registry_ is null)
            return new List<EntityID>();
        List<string> q = Normalize(queryTokens);
        if (q.Count == 0)
            return new List<EntityID>();

        List<EntityID> results = new();
        foreach (EntityID e in registry_.view<NameComponent>().ToArray())
        {
            PositionComponent? pos = registry_.GetComponent<PositionComponent>(e);
            if (pos is null)
                continue;
            if (pos.roomId != roomId)
                continue;
            if (!shape(pos.x - centerX, pos.y - centerY))
                continue;
            if (registry_.HasComponent<InventoryComponent>(e))
                continue;

            NameComponent? name = registry_.GetComponent<NameComponent>(e);
            if (name is null)
                continue;
            if (name.MatchesPhrase(q))
            {
                results.Add(e);
            }
        }
        results.Sort();
        return results;
    }

    public List<EntityID> ScanInShape(int roomId, int centerX, int centerY, Shape shape)
    {
        if (registry_ is null)
            return new List<EntityID>();

        List<EntityID> results = new();
        foreach (EntityID e in registry_.view<NameComponent>().ToArray())
        {
            PositionComponent? pos = registry_.GetComponent<PositionComponent>(e);
            if (pos is null)
                continue;
            if (pos.roomId != roomId)
                continue;
            if (!shape(pos.x - centerX, pos.y - centerY))
                continue;
            if (registry_.HasComponent<InventoryComponent>(e))
                continue;
            results.Add(e);
        }
        results.Sort();
        return results;
    }

    public List<EntityID> FindInGlobal(int roomId, List<string> queryTokens)
    {
        return new List<EntityID>();
    }

    public List<EntityID> FindInEquipment(EntityID inventoryOwner, List<string> queryTokens)
    {
        if (registry_ is null)
            return new List<EntityID>();
        List<string> q = Normalize(queryTokens);
        if (q.Count == 0)
            return new List<EntityID>();
        List<EntityID> results = new();
        EquipmentComponent? equipment = registry_.GetComponent<EquipmentComponent>(inventoryOwner);
        if (equipment is null)
            return new List<EntityID>();
        foreach (KeyValuePair<EquipmentSlot, int> slot in equipment.slots)
        {
            NameComponent? name = registry_.GetComponent<NameComponent>(slot.Value);
            if (name is null)
                continue;
            if (name.MatchesPhrase(q))
            {
                results.Add(slot.Value);
            }
        }
        return results;
    }

    public Dictionary<EntityID, string> FindPlayersGlobally(string queryToken)
    {
        if (registry_ is null)
            return new Dictionary<EntityID, string>();
        string q = queryToken.ToLower();
        if (string.IsNullOrEmpty(queryToken))
            return new Dictionary<EntityID, string>();

        Dictionary<EntityID, string> results = new Dictionary<EntityID, string>();

        List<int> names = registry_.view<NameComponent>();

        foreach (EntityID name in names)
        {
            NameComponent? nameComponent = registry_.GetComponent<NameComponent>(name);

            if (nameComponent.MatchesPhrase(new List<string> { queryToken }))
            {
                results.Add(name, nameComponent.displayName);
            }
        }
        return results;
    }
}
