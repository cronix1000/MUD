namespace MudServer.Utils;

public static class InteractionMessage
{
    public sealed class ResolveResult
    {
        public string message = "";
        public bool fromOverride = false;
    }

    private static ulong Fnv1a(string s)
    {
        ulong hash = 14695981039346656037UL;
        foreach (char c in s)
        {
            hash ^= (byte)c;
            hash *= 1099511628211UL;
        }
        return hash;
    }

    // std::hash picks are not reproducible across languages; this keeps the
    // "varies per entity, action and tick" property with a deterministic FNV-1a
    // base so picks are stable per process run.
    private static ulong PickIndex(long poolSize, int entityID, string action, int tick)
    {
        if (poolSize == 0) return 0;
        unchecked
        {
            ulong h = (uint)entityID;
            h ^= Fnv1a(action) + 0x9e3779b9 + ((h << 6) & ulong.MaxValue) + (h >> 2);
            h ^= (uint)tick + 0x9e3779b9 + ((h << 6) & ulong.MaxValue) + (h >> 2);
            return h % (ulong)poolSize;
        }
    }

    public static string ExpandTokens(string message, Dictionary<string, string> tokens)
    {
        string m = message;
        foreach (KeyValuePair<string, string> pair in tokens)
        {
            string token = "{" + pair.Key + "}";
            int pos = 0;
            while ((pos = m.IndexOf(token, pos, StringComparison.Ordinal)) >= 0)
            {
                m = m.Remove(pos, token.Length).Insert(pos, pair.Value);
                pos += pair.Value.Length;
            }
        }
        return m;
    }

    public static ResolveResult? Resolve(
        Registry registry,
        int entityID,
        string action,
        Dictionary<string, string>? tokens = null,
        int tickCounter = 0)
    {
        InteractionOverrideComponent? comp = registry.GetComponent<InteractionOverrideComponent>(entityID);
        if (comp is null) return null;

        if (!comp.overrides.TryGetValue(action, out List<string>? pool) || pool.Count == 0) return null;

        ResolveResult r = new();
        r.message = pool[(int)PickIndex(pool.Count, entityID, action, tickCounter)];
        r.fromOverride = true;
        r.message = ExpandTokens(r.message, tokens ?? new Dictionary<string, string>());
        return r;
    }
}
