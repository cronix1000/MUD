using System.Text.Json.Nodes;
using MudServer.Core;

namespace MudServer.Core;

public static class MetaRegistry
{
    public enum KeyType { Int, Float, Bool, String }

    public sealed class KeySpec
    {
        public string key;
        public KeyType type;
        public double defaultDouble;
        public string defaultString;
        public bool defaultBool;
        public double minVal;
        public double maxVal;
        public int maxLen;
        public bool hasMin;
        public bool hasMax;
        public bool hasMaxLen;

        public KeySpec(string key, KeyType type, double defaultDouble, string defaultString, bool defaultBool,
            double minVal, double maxVal, int maxLen, bool hasMin, bool hasMax, bool hasMaxLen)
        {
            this.key = key;
            this.type = type;
            this.defaultDouble = defaultDouble;
            this.defaultString = defaultString;
            this.defaultBool = defaultBool;
            this.minVal = minVal;
            this.maxVal = maxVal;
            this.maxLen = maxLen;
            this.hasMin = hasMin;
            this.hasMax = hasMax;
            this.hasMaxLen = hasMaxLen;
        }
    }

    public sealed class EntitySpec
    {
        public string entityType;
        public KeySpec[] keys;

        public EntitySpec(string entityType, KeySpec[] keys)
        {
            this.entityType = entityType;
            this.keys = keys;
        }
    }

    // Per-entity-type key tables. Mirror of MudAdmin/app/utils/metaKeys.ts.
    // Hand-maintained until codegen is added. The C# side falls back to
    // defaults for unknown or invalid values; the JS side validates at save.

    public static readonly KeySpec[] MOB_KEYS =
    {
        new("respawn_seconds",  KeyType.Int,    300, "", false, 0, 86400, 0, true, true, false),
        new("respawn_variance", KeyType.Int,    60,  "", false, 0, 3600,  0, true, true, false),
        new("aggro_radius",     KeyType.Int,    0,   "", false, 0, 30,    0, true, true, false),
        new("xp_reward",        KeyType.Int,    0,   "", false, 0, 100000,0, true, true, false),
        new("death_line",       KeyType.String, 0,   "", false, 0, 0,     200, false, false, true),
        new("taunt_on_hit",     KeyType.String, 0,   "", false, 0, 0,     200, false, false, true),
        new("faction",          KeyType.String, 0,   "", false, 0, 0,     50,  false, false, true),
    };

    public static readonly KeySpec[] ROOM_KEYS =
    {
        new("is_safe",       KeyType.Bool,   0, "", false, 0, 0, 0, false, false, false),
        new("light_level",   KeyType.Int,    0, "", false, 0, 10, 0, true, true, false),
        new("brawl_chance",  KeyType.Float,  0, "", false, 0, 1, 0, true, true, false),
        new("climate_tag",   KeyType.String, 0, "", false, 0, 0, 30, false, false, true),
        new("ambient_sound", KeyType.String, 0, "", false, 0, 0, 50, false, false, true),
    };

    public static readonly KeySpec[] ITEM_KEYS =
    {
        new("max_stack",      KeyType.Int,  1,    "", false, 1, 999, 0, true, true, false),
        new("bind_on_pickup", KeyType.Bool, 0,    "", false, 0, 0, 0, false, false, false),
        new("bind_on_equip",  KeyType.Bool, 0,    "", false, 0, 0, 0, false, false, false),
        new("no_sell",        KeyType.Bool, 0,    "", false, 0, 0, 0, false, false, false),
        new("no_drop",        KeyType.Bool, 0,    "", false, 0, 0, 0, false, false, false),
        new("durability",     KeyType.Int,  100,  "", false, 0, 1000, 0, true, true, false),
        new("required_level", KeyType.Int,  1,    "", false, 1, 100, 0, true, true, false),
        new("rarity",         KeyType.String,0,   "common", false, 0, 0, 20, false, false, true),
    };

    public static readonly KeySpec[] INTERACTABLE_KEYS =
    {
        new("cooldown_seconds",    KeyType.Int, 0,  "", false, 0, 86400, 0, true, true, false),
        new("max_uses_per_player", KeyType.Int, -1, "", false, -1, 1000, 0, true, true, false),
        new("alchemy_circle_id",   KeyType.String, 0, "", false, 0, 0, 200, false, false, true),
    };

    public static readonly EntitySpec[] ENTITY_SPECS =
    {
        new("mob", MOB_KEYS),
        new("room", ROOM_KEYS),
        new("item", ITEM_KEYS),
        new("interactable", INTERACTABLE_KEYS),
    };

    // Validate and apply defaults to a MetaComponent in-place.
    // Unknown keys pass through. Invalid values fall back to defaults.
    // Returns true if anything was changed.
    public static bool ApplyDefaults(string entityType, JsonNode meta)
    {
        EntitySpec? entity = Array.Find(ENTITY_SPECS, e => entityType == e.entityType);
        if (entity is null) return false;

        bool changed = false;

        foreach (KeySpec spec in entity.keys)
        {
            JsonObject metaObject = (JsonObject)meta;
            if (!metaObject.TryGetValueSafe(spec.key, out JsonNode? value) || value is null)
            {
                metaObject[spec.key] = DefaultValue(spec);
                changed = true;
                continue;
            }
            if (!Validate(spec, value))
            {
                Console.Error.WriteLine($"[MetaRegistry] Invalid meta value for {entityType}.{spec.key}; replacing with default.");
                metaObject[spec.key] = DefaultValue(spec);
                changed = true;
            }
        }
        return changed;
    }

    private static JsonNode? DefaultValue(KeySpec spec)
    {
        switch (spec.type)
        {
            case KeyType.Int: return JsonValue.Create((int)spec.defaultDouble);
            case KeyType.Float: return JsonValue.Create(spec.defaultDouble);
            case KeyType.Bool: return JsonValue.Create(spec.defaultBool);
            case KeyType.String: return JsonValue.Create(spec.defaultString);
        }
        return JsonValue.Create((string?)null);
    }

    private static bool Validate(KeySpec spec, JsonNode v)
    {
        switch (spec.type)
        {
            case KeyType.Int:
                if (!v.IsNumberInteger()) return false;
                int i = Utils.SafeJson.CoerceInt(v);
                if (spec.hasMin && i < (int)spec.minVal) return false;
                if (spec.hasMax && i > (int)spec.maxVal) return false;
                return true;
            case KeyType.Float:
                if (!v.IsNumber()) return false;
                double d = Utils.SafeJson.CoerceDouble(v);
                if (spec.hasMin && d < spec.minVal) return false;
                if (spec.hasMax && d > spec.maxVal) return false;
                return true;
            case KeyType.Bool:
                return v.IsBoolean();
            case KeyType.String:
                string? s = Utils.SafeJson.AsString(v);
                if (s is null) return false;
                if (spec.hasMaxLen && s.Length > spec.maxLen) return false;
                return true;
        }
        return false;
    }
}
