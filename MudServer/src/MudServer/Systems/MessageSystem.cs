namespace MudServer.Systems;

public sealed class MessageSystem
{
    public GameContext ctx;

    public MessageSystem(GameContext g)
    {
        ctx = g;
    }

    private static string PlayerDisplayName(Registry r, int playerID)
    {
        NameComponent? n = r.GetComponent<NameComponent>(playerID);
        return n is not null ? n.displayName : "someone";
    }

    private static EquipmentSlot SlotOfItem(Registry r, int playerID, int itemID)
    {
        EquipmentComponent? equip = r.GetComponent<EquipmentComponent>(playerID);
        if (equip is null) return EquipmentSlot.Default;
        foreach (KeyValuePair<EquipmentSlot, int> pair in equip.slots)
        {
            if (pair.Value == itemID) return pair.Key;
        }
        return EquipmentSlot.Default;
    }

    public void SanitizeMessage(ref string message)
    {
    }

    public void SubscribeToEvents()
    {
        ctx.eventBus!.Subscribe(EventType.ItemEquipped, ectx =>
        {
            if (ectx.data is not ItemEquippedEventData d) return;

            NameComponent? itemName = ctx.registry!.GetComponent<NameComponent>(d.itemId);
            if (itemName is null) return;

            Dictionary<string, string> tokens = new()
            {
                { "name", itemName.displayName },
                { "wielder", PlayerDisplayName(ctx.registry, d.player) },
            };
            EquipmentSlot slot = SlotOfItem(ctx.registry, d.player, d.itemId);
            if (slot != EquipmentSlot.Default)
            {
                tokens["slot"] = EquipmentSlotInfo.SlotToString(slot);
            }

            InteractionMessage.ResolveResult? resolved = InteractionMessage.Resolve(ctx.registry, d.itemId, "equip", tokens);
            string fallback = "You equip " + itemName.displayName + ".";
            fallback = InteractionMessage.ExpandTokens(fallback, tokens);
            ToPlayer(d.player, resolved is not null ? resolved.message : fallback);
        });

        ctx.eventBus.Subscribe(EventType.ItemUnequipped, ectx =>
        {
            if (ectx.data is not ItemUnequippedEventData d) return;

            NameComponent? itemName = ctx.registry!.GetComponent<NameComponent>(d.itemId);
            if (itemName is null) return;

            Dictionary<string, string> tokens = new()
            {
                { "name", itemName.displayName },
                { "slot", EquipmentSlotInfo.SlotToString(d.slot) },
                { "wielder", PlayerDisplayName(ctx.registry, d.player) },
            };

            InteractionMessage.ResolveResult? resolved = InteractionMessage.Resolve(ctx.registry, d.itemId, "unequip", tokens);
            string fallback = "You remove " + itemName.displayName + ".";
            fallback = InteractionMessage.ExpandTokens(fallback, tokens);
            ToPlayer(d.player, resolved is not null ? resolved.message : fallback);
        });

        ctx.eventBus.Subscribe(EventType.ItemDropped, ectx =>
        {
            if (ectx.data is not ItemDroppedEventData d) return;

            NameComponent? itemName = ctx.registry!.GetComponent<NameComponent>(d.itemId);
            if (itemName is null) return;

            Dictionary<string, string> tokens = new()
            {
                { "name", itemName.displayName },
                { "wielder", PlayerDisplayName(ctx.registry, d.player) },
            };

            InteractionMessage.ResolveResult? resolved = InteractionMessage.Resolve(ctx.registry, d.itemId, "drop", tokens);
            string fallback = "You drop " + itemName.displayName + ".";
            fallback = InteractionMessage.ExpandTokens(fallback, tokens);
            ToPlayer(d.player, resolved is not null ? resolved.message : fallback);
        });
    }

    public void ToPlayer(int entityID, string msg)
    {
        ClientComponent? client = ctx.registry!.GetComponent<ClientComponent>(entityID);

        if (client is not null)
        {
            client.client!.QueueMessage(TextHelperFunctions.Colorize(msg));
        }
    }

    // Send to everyone in the room (Web Novel 'System' broadcasts)
    public void ToRoom(int roomID, string msg, int excludeID = -1)
    {
    }

    public void ToGlobal(string msg)
    {
    }
}
