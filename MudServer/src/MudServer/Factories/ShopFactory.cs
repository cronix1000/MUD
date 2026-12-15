namespace MudServer.Factories;

public sealed class ShopItem
{
    public string templateId = "";
    public int maxStock = -1;
    public int currentStock = -1;
    public int restockSeconds = 600;
    public int priceOverride = -1;
}

public sealed class ShopKeeper
{
    public string id = "";
    public string mobId = "";
    public double markup = 1.0;
    public double markdown = 1.0;
    public int openHour = 0;
    public int closeHour = 24;
    public string shopType = "";
    public SortedDictionary<string, ShopItem> inventory = new();
}

public sealed class ShopFactory
{
    public GameContext ctx;
    public SortedDictionary<string, ShopKeeper> shops = new();

    public ShopFactory(GameContext g)
    {
        ctx = g;
    }

    public void LoadShopsFromJson(JsonNode data)
    {
        Console.Out.WriteLine("[ShopFactory] Loading shop keepers...");
        int n = 0;
        if (data is not JsonObject) return;

        if (data["shops"] is JsonObject shopData)
        {
            foreach (KeyValuePair<string, JsonNode?> entry in shopData)
            {
                JsonNode j = entry.Value!;
                ShopKeeper k = new()
                {
                    id = entry.Key,
                    mobId = j.SafeValue("mob_id", ""),
                    markup = j.SafeValue("markup", 1.0),
                    markdown = j.SafeValue("markdown", 1.0),
                    openHour = j.SafeValue("open_hour", 0),
                    closeHour = j.SafeValue("close_hour", 24),
                    shopType = j.SafeValue("shop_type", "general"),
                };

                if (j["inventory"] is JsonObject inventory)
                {
                    foreach (KeyValuePair<string, JsonNode?> itemEntry in inventory)
                    {
                        JsonNode itemJson = itemEntry.Value!;
                        ShopItem item = new()
                        {
                            templateId = itemEntry.Key,
                            maxStock = itemJson.SafeValue("max_stock", -1),
                            currentStock = itemJson.SafeValue("current_stock", -1),
                            restockSeconds = itemJson.SafeValue("restock_seconds", 600),
                            priceOverride = itemJson.SafeValue("price_override", -1),
                        };
                        k.inventory[itemEntry.Key] = item;
                    }
                }
                shops[entry.Key] = k;
                n++;
            }
        }
        Console.Out.WriteLine($"[ShopFactory] Loaded {n} shop keepers.");
    }

    public int GetPlayerGold(int playerID, string slot = "")
    {
        string key = slot.Length == 0 ? "gold" : slot;
        PlayerVariablesComponent? vars = ctx.registry?.GetComponent<PlayerVariablesComponent>(playerID);
        if (vars is null) return 0;
        return vars.intVars.TryGetValue(key, out int gold) ? gold : 0;
    }

    public bool SetGold(int playerID, int amount, string slot = "")
    {
        if (amount < 0) return false;
        string key = slot.Length == 0 ? "gold" : slot;
        Registry? registry = ctx.registry;
        if (registry is null) return false;
        PlayerVariablesComponent? vars = registry.GetComponent<PlayerVariablesComponent>(playerID);
        if (vars is null)
        {
            registry.AddComponent(playerID, new PlayerVariablesComponent());
            vars = registry.GetComponent<PlayerVariablesComponent>(playerID);
            if (vars is null) return false;
        }
        vars.intVars[key] = amount;
        return true;
    }

    public int QuoteBuyPrice(string keeperId, string templateId)
    {
        if (!shops.TryGetValue(keeperId, out ShopKeeper? keeper)) return -1;
        if (!keeper.inventory.TryGetValue(templateId, out ShopItem? item)) return -1;
        if (item.priceOverride > 0) return item.priceOverride;

        int baseValue = 0;
        if (ctx.factories is not null && ctx.factories.items.itemTemplates.TryGetValue(templateId, out ItemTemplate? tpl))
        {
            baseValue = tpl.value;
        }
        int price = (int)(baseValue * keeper.markup);
        if (price < 1) price = 1;
        return price;
    }

    public int QuoteSellPrice(string keeperId, string templateId)
    {
        if (!shops.TryGetValue(keeperId, out ShopKeeper? keeper)) return -1;
        if (!keeper.inventory.TryGetValue(templateId, out ShopItem? item))
        {
            if (ctx.factories is not null && ctx.factories.items.itemTemplates.TryGetValue(templateId, out ItemTemplate? tpl))
            {
                return Math.Max(1, tpl.value / 4);
            }
            return 1;
        }
        if (item.priceOverride > 0)
        {
            return Math.Max(1, item.priceOverride / 4);
        }
        int baseValue = 0;
        if (ctx.factories is not null && ctx.factories.items.itemTemplates.TryGetValue(templateId, out ItemTemplate? tpl2))
        {
            baseValue = tpl2.value;
        }
        return Math.Max(1, (int)(baseValue * keeper.markdown));
    }

    public bool Buy(int playerID, string keeperId, string templateId, int qty)
    {
        if (qty <= 0) return false;
        if (!shops.TryGetValue(keeperId, out ShopKeeper? keeper)) return false;
        if (!keeper.inventory.TryGetValue(templateId, out ShopItem? item)) return false;
        if (item.currentStock >= 0 && item.currentStock < qty) return false;

        int unitPrice = QuoteBuyPrice(keeperId, templateId);
        int totalCost = unitPrice * qty;
        int playerGold = GetPlayerGold(playerID);
        if (playerGold < totalCost) return false;

        if (ctx.factories is null || ctx.registry is null) return false;
        InventoryComponent? inventory = ctx.registry.GetComponent<InventoryComponent>(playerID);
        if (inventory is null) return false;

        for (int i = 0; i < qty; ++i)
        {
            if (inventory.items.Count >= inventory.max_slots) return false;
            int newItem = ctx.factories.items.CreateItem(templateId, new JsonObject());
            if (newItem <= 0) return false;
            inventory.items.Add(newItem);
        }

        SetGold(playerID, playerGold - totalCost);
        if (item.currentStock >= 0)
        {
            item.currentStock -= qty;
        }
        ctx.registry.AddComponent(playerID, new InventoryChangedComponent());
        return true;
    }

    public bool Sell(int playerID, string keeperId, string templateId, int qty)
    {
        if (qty <= 0) return false;
        if (!shops.TryGetValue(keeperId, out ShopKeeper? keeper)) return false;

        if (ctx.registry is null) return false;
        InventoryComponent? inventory = ctx.registry.GetComponent<InventoryComponent>(playerID);
        if (inventory is null) return false;

        int found = 0;
        List<int> indices = new();
        for (int i = 0; i < inventory.items.Count && found < qty; ++i)
        {
            ItemComponent? itemComp = ctx.registry.GetComponent<ItemComponent>(inventory.items[i]);
            if (itemComp is not null && itemComp.templateName == templateId)
            {
                indices.Add(i);
                ++found;
            }
        }
        if (found < qty) return false;

        indices.Sort((a, b) => b.CompareTo(a));
        foreach (int idx in indices)
        {
            int itemId = inventory.items[idx];
            inventory.items.RemoveAt(idx);
            ctx.registry.AddComponent(itemId, new DestroyTag());
        }

        int unitPrice = QuoteSellPrice(keeperId, templateId);
        SetGold(playerID, GetPlayerGold(playerID) + unitPrice * qty);

        if (keeper.inventory.TryGetValue(templateId, out ShopItem? item)
            && item.maxStock > 0 && item.currentStock >= 0 && item.currentStock < item.maxStock)
        {
            item.currentStock = Math.Min(item.maxStock, item.currentStock + qty);
        }

        ctx.registry.AddComponent(playerID, new InventoryChangedComponent());
        return true;
    }
}
