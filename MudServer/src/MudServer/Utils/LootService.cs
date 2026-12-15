namespace MudServer.Utils;

public static class LootService
{
    // Rolls a loot table `rolls` times and adds every winning item entity to the
    // receiver's inventory (no ground drop). Queues one aggregated client message
    // when the receiver is a player. Returns the number of items granted, or -1
    // on an empty table, empty roll, or a receiver without an inventory.
    public static int GiveLoot(GameContext ctx, string tableId, EntityID receiver,
                               string sourceName, int rolls = 1)
    {
        if (tableId.Length == 0 || rolls <= 0)
            return -1;

        InventoryComponent? inventory = ctx.registry!.GetComponent<InventoryComponent>(receiver);
        if (inventory is null)
            return -1;

        List<KeyValuePair<string, EntityID>> granted = new();
        for (int i = 0; i < rolls; ++i)
        {
            string itemTemplate = ctx.factories!.loot.RollTable(tableId);
            if (itemTemplate.Length == 0)
                continue;

            int itemEntity = ctx.factories.items.CreateItem(itemTemplate, new JsonObject(), 0, 0, -1);
            if (itemEntity == -1)
            {
                Console.Error.WriteLine($"[Loot] Failed to create item '{itemTemplate}' from table '{tableId}'");
                continue;
            }

            inventory.items.Add(itemEntity);
            granted.Add(new KeyValuePair<string, EntityID>(itemTemplate, itemEntity));
        }

        if (granted.Count == 0)
            return -1;

        ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(receiver);
        if (client is not null)
        {
            SortedDictionary<string, int> counts = new();
            SortedDictionary<string, string> displayNames = new();
            foreach (KeyValuePair<string, EntityID> entry in granted)
            {
                counts.TryGetValue(entry.Key, out int n);
                counts[entry.Key] = n + 1;
                if (!displayNames.ContainsKey(entry.Key))
                {
                    NameComponent? name = ctx.registry.GetComponent<NameComponent>(entry.Value);
                    displayNames[entry.Key] = name is not null ? name.displayName : entry.Key;
                }
            }

            string listing = "";
            bool first = true;
            foreach (KeyValuePair<string, int> entry in counts)
            {
                if (!first)
                    listing += ", ";
                listing += entry.Value > 1
                    ? entry.Value + "x " + displayNames[entry.Key]
                    : displayNames[entry.Key];
                first = false;
            }

            JsonArray itemsJson = new();
            foreach (KeyValuePair<string, EntityID> entry in granted)
                itemsJson.Add(entry.Key);

            client.QueueGameMessage(new GameMessage(
                "loot_item",
                "&YYou loot " + listing + " from the " + sourceName + ".&X",
                new JsonObject { ["items"] = itemsJson, ["source"] = sourceName }.ToJsonString()));
        }

        Console.Out.WriteLine($"[Loot] Entity {receiver} looted {granted.Count} item(s) from table '{tableId}' ({sourceName})");
        return granted.Count;
    }
}
