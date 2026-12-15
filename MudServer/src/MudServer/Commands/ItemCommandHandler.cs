namespace MudServer.Commands;

public static class ItemCommandHandler
{
    public static void RegisterAll(CommandRegistry registry)
    {
        registry.RegisterWithAliases("pickup", HandlePickup, new List<string> { "get", "take" }, PermissionLevel.Player);
        registry.RegisterWithAliases("drop", HandleDrop, new List<string>(), PermissionLevel.Player);
        registry.RegisterWithAliases("equip", HandleEquip, new List<string> { "wear", "wield" }, PermissionLevel.Player);
        registry.RegisterWithAliases("inventory", HandleInventory, new List<string> { "i", "inv" }, PermissionLevel.Player);
        registry.RegisterWithAliases("equipment", HandleEquipment, new List<string> { "eq" }, PermissionLevel.Player);
        registry.RegisterWithAliases("unequip", HandleUnequip, new List<string> { "remove" }, PermissionLevel.Player);
    }

    private static CommandResult HandlePickup(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Pickup what?");
        }

        EntityID playerID = client.playerEntityID;
        PositionComponent? playerPos = ctx.registry!.GetComponent<PositionComponent>(playerID);
        if (playerPos is null)
        {
            return CommandResult.Failure("You are nowhere.");
        }

        List<EntityID> hits = ctx.entityFind!.FindByShape(
            playerPos.roomId, playerPos.x, playerPos.y,
            parameters, EntityResolver.ShapeAround());

        if (hits.Count == 0)
        {
            return CommandResult.Failure("You don't see that here.");
        }

        if (hits.Count > 1)
        {
            TargetingIntentComponent intent = new()
            {
                sourceID = playerID,
                targetName = "",
                candidates = new List<int>(hits),
                queryTokens = new List<string>(parameters),
                roomId = playerPos.roomId,
                promptExpireTime = 30.0f,
                elapsedTime = 0.0f
            };
            ctx.registry.RemoveComponent<TargetingIntentComponent>(playerID);
            ctx.registry.AddComponent(playerID, intent);

            string @out = "Which one did you mean?\r\n";
            for (int i = 0; i < hits.Count; ++i)
            {
                NameComponent? name = ctx.registry.GetComponent<NameComponent>(hits[i]);
                @out += "  " + (i + 1) + ". " + (name is not null ? name.displayName : "something") + "\r\n";
            }
            @out += "Pick 1-" + hits.Count + " or refine your search.\r\n";
            return CommandResult.Success(@out);
        }

        EntityID target = hits[0];
        if (!ctx.registry.HasComponent<ItemComponent>(target))
        {
            return CommandResult.Failure("You can't pick that up.");
        }

        ctx.registry.AddComponent(playerID, new PickupItemIntentComponent { itemID = target });
        return CommandResult.Success();
    }

    private static CommandResult HandleDrop(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Drop what?");
        }

        EntityID playerID = client.playerEntityID;
        PositionComponent? playerPos = ctx.registry!.GetComponent<PositionComponent>(playerID);
        if (playerPos is null)
        {
            return CommandResult.Failure("You are nowhere.");
        }

        int target = -1;

        if (int.TryParse(parameters[0], out int id))
        {
            EquipmentComponent? equip = ctx.registry.GetComponent<EquipmentComponent>(playerID);
            if (equip is not null)
            {
                foreach (KeyValuePair<EquipmentSlot, int> pair in equip.slots)
                {
                    if (pair.Value == id) { target = id; break; }
                }
            }
            if (target == -1)
            {
                InventoryComponent? inv = ctx.registry.GetComponent<InventoryComponent>(playerID);
                if (inv is not null)
                {
                    foreach (int e in inv.items)
                    {
                        if (e == id) { target = id; break; }
                    }
                }
            }
        }
        else
        {
            List<EntityID> hits = ctx.entityFind!.FindInEquipment(playerID, parameters);
            if (hits.Count > 0) target = hits[0];
            if (target == -1)
            {
                InventoryComponent? inv = ctx.registry.GetComponent<InventoryComponent>(playerID);
                if (inv is not null)
                {
                    foreach (int e in inv.items)
                    {
                        NameComponent? name = ctx.registry.GetComponent<NameComponent>(e);
                        if (name is null) continue;
                        string lower = TextHelperFunctions.ToLower(name.displayName);
                        bool match = true;
                        foreach (string tok in parameters)
                        {
                            if (!lower.Contains(tok, StringComparison.Ordinal))
                            {
                                match = false;
                                break;
                            }
                        }
                        if (match) { target = e; break; }
                    }
                }
            }
        }

        if (target == -1)
        {
            return CommandResult.Failure("You don't have that.");
        }

        bool isEquipped = false;
        EquipmentSlot equippedSlot = EquipmentSlot.Default;
        EquipmentComponent? equipComp = ctx.registry.GetComponent<EquipmentComponent>(playerID);
        if (equipComp is not null)
        {
            foreach (KeyValuePair<EquipmentSlot, int> pair in equipComp.slots)
            {
                if (pair.Value == target) { isEquipped = true; equippedSlot = pair.Key; break; }
            }
        }

        if (isEquipped)
        {
            ctx.registry.AddComponent(playerID, new UnequipItemIntentComponent { itemId = target, slot = equippedSlot });
        }

        ctx.registry.AddComponent(playerID, new DropItemIntentComponent { itemID = target });
        return CommandResult.Success("You drop the item.");
    }

    private static CommandResult HandleEquip(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Equip what?");
        }

        EntityID playerID = client.playerEntityID;
        EquipmentSlot slot = EquipmentSlot.Default;
        int itemStart = 0;

        if (parameters.Count >= 2)
        {
            EquipmentSlot parsed = EquipmentSlotInfo.ParseSlotString(parameters[0]);
            if (parsed != EquipmentSlot.Default)
            {
                slot = parsed;
                itemStart = 1;
            }
        }

        if (itemStart == 0 && int.TryParse(parameters[0], out int actualID))
        {
            ctx.registry!.AddComponent(playerID, new EquipItemIntentComponent { itemId = actualID, slot = slot });
            return CommandResult.Success("You prepare to equip the item.");
        }

        PositionComponent? playerPos = ctx.registry!.GetComponent<PositionComponent>(playerID);
        if (playerPos is null)
        {
            return CommandResult.Failure("You are nowhere.");
        }

        List<string> itemQuery = parameters.GetRange(itemStart, parameters.Count - itemStart);
        ctx.entityFind!.FindByShape(
            playerPos.roomId, playerPos.x, playerPos.y,
            itemQuery, EntityResolver.ShapeAround());

        int candidateId = -1;

        InventoryComponent? inv = ctx.registry.GetComponent<InventoryComponent>(playerID);
        if (inv is not null)
        {
            foreach (int itemId in inv.items)
            {
                NameComponent? name = ctx.registry.GetComponent<NameComponent>(itemId);
                if (name is null) continue;
                string lower = TextHelperFunctions.ToLower(name.displayName);
                bool match = true;
                foreach (string tok in itemQuery)
                {
                    if (!lower.Contains(tok, StringComparison.Ordinal))
                    {
                        match = false;
                        break;
                    }
                }
                if (match)
                {
                    candidateId = itemId;
                    break;
                }
            }
        }

        if (candidateId == -1)
        {
            return CommandResult.Failure("You don't have that item.");
        }

        ctx.registry.AddComponent(playerID, new EquipItemIntentComponent { itemId = candidateId, slot = slot });
        return CommandResult.Success("You prepare to equip the item.");
    }

    private static CommandResult HandleInventory(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        InventoryComponent? inv = ctx.registry!.GetComponent<InventoryComponent>(client.playerEntityID);
        if (inv is null)
        {
            return CommandResult.Failure("You have no inventory.");
        }

        string @out = "===== [ INVENTORY ] =====\r\n";
        int n = 0;
        foreach (int itemId in inv.items)
        {
            n++;
            NameComponent? name = ctx.registry.GetComponent<NameComponent>(itemId);
            ArmourComponent? armour = ctx.registry.GetComponent<ArmourComponent>(itemId);
            string typeColumn;
            if (armour is not null)
            {
                ItemComponent? itemC = ctx.registry.GetComponent<ItemComponent>(itemId);
                if (itemC is not null && itemC.allowedSlots.Count > 0)
                {
                    typeColumn = EquipmentSlotInfo.SlotToString(itemC.allowedSlots[0]);
                }
                else
                {
                    typeColumn = "General";
                }
            }
            else
            {
                typeColumn = "General";
            }
            @out += Pad(n.ToString(), 3) + " | "
                + Pad(name is not null ? name.displayName : "?", 24) + " | "
                + Pad(typeColumn, 9) + " | item\r\n";
        }
        return CommandResult.Success(@out);
    }

    private static readonly EquipmentSlot[] kAllSlots =
    {
        EquipmentSlot.Helmet,
        EquipmentSlot.Chest,
        EquipmentSlot.Bracers,
        EquipmentSlot.Leggings,
        EquipmentSlot.MainArm,
        EquipmentSlot.OffHand,
        EquipmentSlot.Shoulders,
        EquipmentSlot.Knees,
        EquipmentSlot.Shoes,
        EquipmentSlot.Necklace,
        EquipmentSlot.Back,
        EquipmentSlot.Waist,
        EquipmentSlot.Wrists,
        EquipmentSlot.Finger1,
        EquipmentSlot.Finger2,
        EquipmentSlot.Finger3,
        EquipmentSlot.Finger4,
        EquipmentSlot.Finger5,
        EquipmentSlot.Finger6,
        EquipmentSlot.Finger7,
        EquipmentSlot.Finger8,
        EquipmentSlot.Finger9,
        EquipmentSlot.Finger10,
    };

    private static CommandResult HandleEquipment(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        EntityID playerID = client.playerEntityID;
        EquipmentComponent? equipment = ctx.registry!.GetComponent<EquipmentComponent>(playerID);
        if (equipment is null)
        {
            return CommandResult.Failure("You have no equipment.");
        }

        string @out = "===== [ EQUIPMENT ] =====\r\n";

        foreach (EquipmentSlot slot in kAllSlots)
        {
            @out += Pad(EquipmentSlotInfo.SlotToString(slot), 14) + " : ";
            if (equipment.slots.TryGetValue(slot, out int item) && item > 0)
            {
                NameComponent? name = ctx.registry.GetComponent<NameComponent>(item);
                @out += name is not null ? name.displayName : "(unknown)";
            }
            else
            {
                @out += "-";
            }
            @out += "\r\n";
        }

        return CommandResult.Success(@out);
    }

    private static CommandResult HandleUnequip(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        EntityID playerID = client.playerEntityID;

        if (parameters.Count == 0)
        {
            return CommandResult.Failure("Unequip what?");
        }
        int target = -1;
        EquipmentSlot slotHint = EquipmentSlotInfo.ParseSlotString(parameters[0]);
        if (slotHint != EquipmentSlot.Default)
        {
            EquipmentComponent? equipment = ctx.registry!.GetComponent<EquipmentComponent>(playerID);
            if (equipment is not null)
            {
                if (equipment.slots.TryGetValue(slotHint, out int item)) target = item;
            }
        }
        if (target == -1)
        {
            List<EntityID> hits = ctx.entityFind!.FindInEquipment(playerID, parameters);
            if (hits.Count > 0) target = hits[0];
        }
        if (target == -1)
        {
            return CommandResult.Failure("You don't have that equipped.");
        }

        EquipmentSlot resolvedSlot = slotHint;
        if (resolvedSlot == EquipmentSlot.Default)
        {
            EquipmentComponent? equip = ctx.registry!.GetComponent<EquipmentComponent>(playerID);
            if (equip is not null) resolvedSlot = EquipmentSlotInfo.FindSlotOfEntity(equip, target);
        }
        ctx.registry!.AddComponent(playerID, new UnequipItemIntentComponent { itemId = target, slot = resolvedSlot });

        return CommandResult.Success("You try to unequip.");
    }

    // std::setw right-alignment equivalent (ASCII padding, matching the C++ output width).
    private static string Pad(string s, int width)
    {
        if (s.Length >= width) return s;
        return s.PadLeft(width);
    }
}
