using System.Text.Json.Nodes;

namespace MudServer.Utils;

// Every doc lookup falls back instead of crashing the server. A
// present-but-wrong-typed field is an authoring error, so it warns while still
// falling back.
public static class SafeJson
{
    public static bool TryGetValueSafe(this JsonObject o, string key, out JsonNode? value)
    {
        foreach (KeyValuePair<string, JsonNode?> entry in o)
        {
            if (string.Equals(entry.Key, key, StringComparison.Ordinal))
            {
                value = entry.Value;
                return true;
            }
        }
        value = null;
        return false;
    }

    public static T SafeValue<T>(this JsonNode? j, string key, T defaultValue)
    {
        if (j is not JsonObject o || !o.TryGetValueSafe(key, out JsonNode? v) || v is null)
        {
            return defaultValue;
        }
        try
        {
            return (T)Convert(v, typeof(T));
        }
        catch (Exception)
        {
            Console.Error.WriteLine($"[SafeJson] field '{key}' has unexpected type ({KindName(v)}), using default");
            return defaultValue;
        }
    }

    public static JsonNode SafeValue(this JsonNode? j, string key, JsonNode defaultValue)
    {
        if (j is not JsonObject o || !o.TryGetValueSafe(key, out JsonNode? v) || v is null)
        {
            return defaultValue.DeepClone();
        }
        return v.DeepClone();
    }

    public static List<string> SafeValue(this JsonNode? j, string key, List<string> defaultValue)
    {
        if (j is not JsonObject o || !o.TryGetValueSafe(key, out JsonNode? v) || v is not JsonArray a)
        {
            return defaultValue;
        }
        List<string> values = new();
        foreach (JsonNode? item in a)
        {
            if (item is JsonValue value && value.TryGetValue<string>(out string? s))
            {
                values.Add(s);
            }
        }
        return values;
    }

    private static object Convert(JsonNode v, Type target)
    {
        if (target == typeof(string))
        {
            return AsString(v) ?? throw new InvalidOperationException();
        }
        if (target == typeof(int))
        {
            return CoerceInt(v);
        }
        if (target == typeof(float))
        {
            return (float)CoerceDouble(v);
        }
        if (target == typeof(double))
        {
            return CoerceDouble(v);
        }
        if (target == typeof(bool))
        {
            return AsBool(v) ?? throw new InvalidOperationException();
        }
        throw new InvalidOperationException();
    }

    public static int CoerceInt(JsonNode v)
    {
        if (v is JsonValue value)
        {
            if (value.TryGetValue<int>(out int i)) return i;
            if (value.TryGetValue<long>(out long l)) return (int)l;
            if (value.TryGetValue<double>(out double d)) return (int)d;
        }
        throw new InvalidOperationException();
    }

    public static double CoerceDouble(JsonNode v)
    {
        if (v is JsonValue value)
        {
            if (value.TryGetValue<double>(out double d)) return d;
            if (value.TryGetValue<long>(out long l)) return l;
        }
        throw new InvalidOperationException();
    }

    public static string? AsString(JsonNode? v)
    {
        if (v is JsonValue value && value.TryGetValue<string>(out string? s))
        {
            return s;
        }
        return null;
    }

    public static bool? AsBool(JsonNode? v)
    {
        if (v is JsonValue value && value.TryGetValue<bool>(out bool b))
        {
            return b;
        }
        return null;
    }

    public static bool IsObject(this JsonNode? v)
    {
        return v is JsonObject;
    }

    public static bool IsArray(this JsonNode? v)
    {
        return v is JsonArray;
    }

    public static bool IsString(this JsonNode? v)
    {
        return v is JsonValue value && value.TryGetValue<string>(out _);
    }

    public static bool IsNumberInteger(this JsonNode? v)
    {
        return v is JsonValue value
            && (value.TryGetValue<int>(out _) || value.TryGetValue<long>(out _));
    }

    public static bool IsNumberFloat(this JsonNode? v)
    {
        return v is JsonValue value
            && value.TryGetValue<double>(out double d)
            && !(value.TryGetValue<int>(out _) || value.TryGetValue<long>(out _));
    }

    public static bool IsBoolean(this JsonNode? v)
    {
        return v is JsonValue value && value.TryGetValue<bool>(out _);
    }

    public static bool IsNumber(this JsonNode? v)
    {
        return v is JsonValue value
            && (value.TryGetValue<int>(out _) || value.TryGetValue<long>(out _)
                || value.TryGetValue<double>(out _));
    }

    public static bool Has(this JsonNode? v, string key)
    {
        return v is JsonObject o && o.ContainsKey(key);
    }

    public static string? GetString(this JsonNode? v, string key)
    {
        return AsString(v?[key]);
    }

    private static string KindName(JsonNode v)
    {
        return v switch
        {
            JsonObject => "object",
            JsonArray => "array",
            JsonValue value when value.TryGetValue<bool>(out _) => "boolean",
            JsonValue value when value.TryGetValue<string>(out _) => "string",
            JsonValue => "number",
            _ => "null"
        };
    }
}
