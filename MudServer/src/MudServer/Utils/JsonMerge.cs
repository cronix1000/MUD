using System.Text.Json.Nodes;

namespace MudServer.Utils;

// nlohmann's json::update / MergeDocs semantics: objects merge recursively,
// arrays and scalars replace wholesale.
public static class JsonMerge
{
    public static void MergeInto(JsonObject target, JsonObject source)
    {
        foreach (KeyValuePair<string, JsonNode?> entry in source)
        {
            if (target.TryGetValueSafe(entry.Key, out JsonNode? existing)
                && existing is JsonObject existingObject
                && entry.Value is JsonObject sourceObject)
            {
                MergeInto(existingObject, sourceObject);
            }
            else
            {
                target[entry.Key] = entry.Value?.DeepClone();
            }
        }
    }

    public static JsonNode MergeDocs(JsonNode? @base, JsonNode? overlay)
    {
        if (@base is not JsonObject baseObject || overlay is not JsonObject overlayObject)
        {
            return overlay?.DeepClone() ?? (JsonNode)new JsonObject();
        }
        JsonObject result = (JsonObject)baseObject.DeepClone();
        MergeInto(result, overlayObject);
        return result;
    }

    public static void StripNulls(JsonNode node)
    {
        if (node is JsonObject o)
        {
            List<string> nullKeys = new();
            foreach (KeyValuePair<string, JsonNode?> entry in o)
            {
                if (entry.Value is null)
                {
                    nullKeys.Add(entry.Key);
                }
                else
                {
                    StripNulls(entry.Value);
                }
            }
            foreach (string key in nullKeys)
            {
                o.Remove(key);
            }
        }
        else if (node is JsonArray a)
        {
            foreach (JsonNode? item in a)
            {
                if (item is not null)
                {
                    StripNulls(item);
                }
            }
        }
    }
}
