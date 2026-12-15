namespace MudServer.Systems;

public sealed class CraftSystem
{
    public GameContext ctx;

    public CraftSystem(GameContext g)
    {
        ctx = g;
    }

    public void run()
    {
    }

    public void ProcessCraft(int sourceID, int skillID, float yieldMultiplier)
    {
        ClientComponent? client = ctx.registry!.GetComponent<ClientComponent>(sourceID);
        if (client is null || client.client is null) return;

        if (ctx.factories is null)
        {
            client.client.QueueMessage("Crafting system unavailable.");
            return;
        }

        string skillKey = ctx.factories.skills.GetSkillKey(skillID);
        if (skillKey.Length == 0)
        {
            client.client.QueueMessage("That skill cannot be used for crafting.");
            return;
        }

        RecipeDef? recipe = ctx.factories.recipes.GetBySkill(skillKey);
        if (recipe is null)
        {
            client.client.QueueMessage("You don't know a recipe tied to that skill.");
            return;
        }

        InventoryComponent? inventory = ctx.registry.GetComponent<InventoryComponent>(sourceID);
        if (inventory is null)
        {
            client.client.QueueMessage("You have no inventory.");
            return;
        }

        List<int> consumedIndices = new();
        foreach (RecipeInput input in recipe.inputs)
        {
            int found = 0;
            for (int i = 0; i < inventory.items.Count && found < input.quantity; ++i)
            {
                ItemComponent? itemComp = ctx.registry.GetComponent<ItemComponent>(inventory.items[i]);
                if (itemComp is not null && itemComp.templateName == input.templateId)
                {
                    consumedIndices.Add(i);
                    ++found;
                }
            }
            if (found < input.quantity)
            {
                client.client.QueueMessage("You lack the materials to craft " + recipe.name + ".");
                return;
            }
        }

        consumedIndices.Sort((a, b) => b.CompareTo(a));
        foreach (int idx in consumedIndices)
        {
            int consumedItem = inventory.items[idx];
            inventory.items.RemoveAt(idx);
            ctx.registry.AddComponent(consumedItem, new DestroyTag());
        }

        int totalYield = (int)Math.Max(1.0, Math.Floor((double)yieldMultiplier));
        foreach (RecipeOutput output in recipe.outputs)
        {
            int amount = output.quantity * totalYield;
            for (int i = 0; i < amount; ++i)
            {
                int newItem = ctx.factories.items.CreateItem(output.templateId, new JsonObject());
                if (newItem > 0 && inventory.items.Count < inventory.max_slots)
                {
                    inventory.items.Add(newItem);
                }
                else if (newItem > 0)
                {
                    PositionComponent? pos = ctx.registry.GetComponent<PositionComponent>(sourceID);
                    if (pos is not null)
                    {
                        ctx.registry.AddComponent(newItem, new PositionComponent { x = pos.x, y = pos.y, roomId = pos.roomId });
                    }
                }
            }
        }

        client.client.QueueMessage("You craft " + recipe.name + ".");
        ctx.registry.AddComponent<InventoryChangedComponent>(sourceID);

        if (recipe.experienceGain > 0 && ctx.scripts is not null)
        {
            ctx.scripts.GrantExperience(sourceID, recipe.experienceGain, "craft:" + recipe.id);
        }
    }
}
