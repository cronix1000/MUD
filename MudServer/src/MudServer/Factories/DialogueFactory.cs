namespace MudServer.Factories;

public sealed class DialogueOption
{
    public string text = "";
    public string targetNode = "";
    public string luaCallback = "";
}

public sealed class DialogueNode
{
    public string text = "";
    public List<DialogueOption> options = new();
}

public sealed class VoiceSet
{
    public List<string> idleLines = new();
    public List<string> combatLines = new();
    public List<string> deathLines = new();
}

public sealed class DialogueFactory
{
    public GameContext ctx;
    public SortedDictionary<string, DialogueNode> dialogueNodes = new();
    public SortedDictionary<string, VoiceSet> voiceLibrary = new();

    public DialogueFactory(GameContext g)
    {
        ctx = g;
    }

    public void LoadDialogueAndVoicesFromJson(JsonNode data)
    {
        foreach (KeyValuePair<string, JsonNode?> entry in (JsonObject)data)
        {
            JsonNode val = entry.Value!;
            if (val.Has("text"))
            {
                DialogueNode node = new();
                node.text = val.SafeValue("text", "...");

                if (val["options"] is JsonArray options)
                {
                    foreach (JsonNode? optJson in options)
                    {
                        node.options.Add(new DialogueOption
                        {
                            text = optJson.SafeValue("text", "Continue..."),
                            targetNode = optJson.SafeValue("targetNode", "EXIT"),
                            luaCallback = optJson.SafeValue("luaCallback", ""),
                        });
                    }
                }
                else
                {
                    node.options.Add(new DialogueOption { text = "Close", targetNode = "EXIT", luaCallback = "" });
                }
                dialogueNodes[entry.Key] = node;
            }
            else if (val.Has("idle") || val.Has("combat"))
            {
                VoiceSet vs = new()
                {
                    idleLines = val.SafeValue("idle", new List<string>()),
                    combatLines = val.SafeValue("combat", new List<string>()),
                    deathLines = val.SafeValue("death", new List<string>()),
                };
                voiceLibrary[entry.Key] = vs;
            }
        }
    }

    public void AttachDialogue(EntityID id, string startNodeID)
    {
        if (dialogueNodes.ContainsKey(startNodeID))
        {
            ctx.registry!.AddComponent(id, new DialogueComponent { startNodeID = startNodeID });
        }
    }

    public void AttachVoice(EntityID id, string voiceSetID)
    {
        if (voiceLibrary.TryGetValue(voiceSetID, out VoiceSet? vs))
        {
            ctx.registry!.AddComponent(id, new VoiceComponent
            {
                idleLines = vs.idleLines,
                combatLines = vs.combatLines,
                deathLines = vs.deathLines,
            });
        }
    }
}
