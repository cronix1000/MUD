namespace MudServer.Systems;

public sealed class InventorySystem
{
    public GameContext ctx;

    public InventorySystem(GameContext g)
    {
        ctx = g;
    }

    private static void ApplyStatBonus(StatComponent stats, string key, int val)
    {
        if (key == "strength")
            stats.Strength += val;
        else if (key == "armour")
            stats.Armour += val;
        else if (key == "health" || key == "hp")
            stats.MaxHealth += val;
        else if (key == "mana")
            stats.Mana += val;
        else if (key == "magic_defense")
            stats.MagicDefense += val;
    }

    private static void RevokeSkillAliases(GameContext ctx, EntityID player, int itemId)
    {
        SkillHolderComponent? skillHolder = ctx.registry!.GetComponent<SkillHolderComponent>(player);
        ItemComponent? itemComp = ctx.registry.GetComponent<ItemComponent>(itemId);
        if (skillHolder is null || itemComp is null)
            return;

        foreach (int sId in itemComp.extraSkillIds)
        {
            SkillDefinitionComponent? skillDef = ctx.registry.GetComponent<SkillDefinitionComponent>(sId);
            if (skillDef is null)
                continue;
            if (skillHolder.skillAliases.TryGetValue(skillDef.verb, out int aliasId) && aliasId == sId)
            {
                skillHolder.skillAliases.Remove(skillDef.verb);
            }
        }
    }

    // Snapshot: each loop removes the iterated component type.
    public void Run(float dt)
    {
        // Use the new, efficient view to iterate over entities wanting to equip an item.
        foreach (EntityID entity in ctx.registry!.view<EquipItemIntentComponent>().ToArray())
        {
            EquipItemIntentComponent? intent = ctx.registry.GetComponent<EquipItemIntentComponent>(entity);
            if (intent is null)
                continue;

            InventoryComponent? inventory = ctx.registry.GetComponent<InventoryComponent>(entity);
            EquipmentComponent? equipment = ctx.registry.GetComponent<EquipmentComponent>(entity);

            // Ensure the entity has the necessary components to perform this action.
            if (inventory is null || equipment is null)
            {
                ctx.registry.RemoveComponent<EquipItemIntentComponent>(entity);
                continue;
            }

            EquipmentSlot finalSlot = EquipmentSlot.Default;
            bool didEquip = false;

            WeaponComponent? weapon = ctx.registry.GetComponent<WeaponComponent>(intent.itemId);
            if (weapon is not null)
            {
                EquipmentSlot slot = intent.slot;
                if (slot == EquipmentSlot.Default)
                {
                    slot = EquipmentSlot.MainArm;
                }

                if (weapon.twoHanded && slot == EquipmentSlot.MainArm &&
                    equipment.slots.TryGetValue(EquipmentSlot.OffHand, out int offHand) && offHand > 0)
                {
                    inventory.items.Add(equipment.slots[EquipmentSlot.OffHand]);
                    RevokeSkillAliases(ctx, entity, equipment.slots[EquipmentSlot.OffHand]);
                    equipment.slots.Remove(EquipmentSlot.OffHand);
                }

                // Unequip old item, if any.
                if (equipment.slots.TryGetValue(slot, out int oldItem) && oldItem > 0)
                {
                    inventory.items.Add(equipment.slots[slot]);
                    RevokeSkillAliases(ctx, entity, equipment.slots[slot]);
                }

                equipment.slots[slot] = intent.itemId;
                finalSlot = slot;
                didEquip = true;

                // Update the extra skill aliases from the item.
                ItemComponent? itemComp = ctx.registry.GetComponent<ItemComponent>(intent.itemId);
                SkillHolderComponent? skillHolder = ctx.registry.GetComponent<SkillHolderComponent>(entity);
                if (skillHolder is not null && itemComp is not null)
                {
                    foreach (int sId in itemComp.extraSkillIds)
                    {
                        SkillDefinitionComponent? nameComp = ctx.registry.GetComponent<SkillDefinitionComponent>(sId);
                        if (nameComp is not null)
                        {
                            // e.g. skillAliases["Heavy Slam"] = 402;
                            skillHolder.skillAliases[nameComp.verb] = sId;
                        }
                    }
                }
            }

            ArmourComponent? armour = ctx.registry.GetComponent<ArmourComponent>(intent.itemId);
            if (armour is not null)
            {
                ItemComponent? itemC = ctx.registry.GetComponent<ItemComponent>(intent.itemId);
                EquipmentSlot slot = EquipmentSlot.Default;
                if (itemC is not null && itemC.allowedSlots.Count > 0)
                {
                    bool intentValid = itemC.allowedSlots.Contains(intent.slot);
                    if (intent.slot != EquipmentSlot.Default && intentValid)
                    {
                        slot = intent.slot;
                    }
                    else
                    {
                        slot = EquipmentSlotInfo.PickFirstAllowedEmpty(equipment, itemC.allowedSlots);
                        if (slot == EquipmentSlot.Default)
                        {
                            slot = itemC.allowedSlots[0];
                        }
                    }
                }
                if (slot == EquipmentSlot.Default)
                {
                    slot = EquipmentSlot.Chest;
                }
                if (equipment.slots.TryGetValue(slot, out int oldArmour) && oldArmour > 0)
                {
                    inventory.items.Add(equipment.slots[slot]);
                }
                equipment.slots[slot] = intent.itemId;
                finalSlot = slot;
                didEquip = true;
            }

            if (!didEquip)
            {
                ctx.registry.RemoveComponent<EquipItemIntentComponent>(entity);
                continue;
            }

            // Lua hook: per-item on_equip script
            bool cancel = false;
            if (ctx.scripts is not null)
            {
                ScriptComponent? scriptComp = ctx.registry.GetComponent<ScriptComponent>(intent.itemId);
                if (scriptComp is not null && scriptComp.scripts_path.TryGetValue("on_equip", out string? onEquip) && onEquip.Length > 0)
                {
                    ItemScriptContext isctx = new()
                    {
                        userID = entity,
                        itemID = intent.itemId,
                        slot = (int)finalSlot
                    };
                    ItemComponent? itemC = ctx.registry.GetComponent<ItemComponent>(intent.itemId);
                    if (itemC is not null)
                        isctx.itemTemplateID = itemC.templateName;
                    PositionComponent? playerPos = ctx.registry.GetComponent<PositionComponent>(entity);
                    if (playerPos is not null)
                    {
                        isctx.roomID = playerPos.roomId;
                        isctx.x = playerPos.x;
                        isctx.y = playerPos.y;
                    }
                    ItemScriptResult res = ctx.scripts.ExecuteItemScript(onEquip, "on_execute", isctx);
                    if (res.message.Length > 0)
                    {
                        ClientComponent? clientComp = ctx.registry.GetComponent<ClientComponent>(entity);
                        if (clientComp is not null && clientComp.client is not null)
                        {
                            clientComp.client.QueueMessage(res.message);
                        }
                    }
                    if (res.cancelEquip)
                    {
                        cancel = true;
                    }
                }
            }

            if (cancel)
            {
                // Revert: free the slot; the item never left the inventory list.
                RevokeSkillAliases(ctx, entity, intent.itemId);
                equipment.slots.Remove(finalSlot);
                if (!inventory.items.Contains(intent.itemId))
                {
                    inventory.items.Add(intent.itemId);
                }
                ctx.registry.RemoveComponent<EquipItemIntentComponent>(entity);
                continue;
            }

            inventory.items.Remove(intent.itemId);

            // Publish event and mark inventory as changed.
            EventContext data = new() { data = new ItemEquippedEventData(entity, intent.itemId, finalSlot) };
            ctx.eventBus!.Publish(EventType.ItemEquipped, data);
            ctx.registry.AddComponent<InventoryChangedComponent>(entity);

            RecalculateStats(entity);

            // Remove the intent component after it has been fully processed.
            ctx.registry.RemoveComponent<EquipItemIntentComponent>(entity);
        }

        foreach (EntityID entity in ctx.registry.view<UnequipItemIntentComponent>().ToArray())
        {
            UnequipItemIntentComponent? intent = ctx.registry.GetComponent<UnequipItemIntentComponent>(entity);
            if (intent is null)
            {
                ctx.registry.RemoveComponent<UnequipItemIntentComponent>(entity);
                continue;
            }

            InventoryComponent? inventory = ctx.registry.GetComponent<InventoryComponent>(entity);
            EquipmentComponent? equipment = ctx.registry.GetComponent<EquipmentComponent>(entity);

            if (inventory is null || equipment is null)
            {
                ctx.registry.RemoveComponent<UnequipItemIntentComponent>(entity);
                continue;
            }

            int itemID = intent.itemId;
            EquipmentSlot targetSlot = intent.slot;

            if (targetSlot == EquipmentSlot.Default)
            {
                targetSlot = EquipmentSlotInfo.FindSlotOfEntity(equipment, itemID);
            }

            bool removed = false;
            if (targetSlot != EquipmentSlot.Default &&
                equipment.slots.TryGetValue(targetSlot, out int slotItem) && slotItem == itemID)
            {
                equipment.slots.Remove(targetSlot);
                inventory.items.Add(itemID);
                removed = true;
            }
            else
            {
                foreach (KeyValuePair<EquipmentSlot, int> pair in equipment.slots.ToArray())
                {
                    if (pair.Value == itemID)
                    {
                        targetSlot = pair.Key;
                        equipment.slots.Remove(pair.Key);
                        inventory.items.Add(itemID);
                        removed = true;
                        break;
                    }
                }
            }

            if (removed)
            {
                ItemComponent? itemComp = ctx.registry.GetComponent<ItemComponent>(itemID);

                // Lua hook: per-item on_unequip script (cancellable).
                bool cancel = false;
                if (ctx.scripts is not null)
                {
                    ScriptComponent? scriptComp = ctx.registry.GetComponent<ScriptComponent>(itemID);
                    if (scriptComp is not null && scriptComp.scripts_path.TryGetValue("on_unequip", out string? onUnequip) && onUnequip.Length > 0)
                    {
                        ItemScriptContext isctx = new()
                        {
                            userID = entity,
                            itemID = itemID,
                            slot = (int)targetSlot
                        };
                        if (itemComp is not null)
                            isctx.itemTemplateID = itemComp.templateName;
                        PositionComponent? playerPos = ctx.registry.GetComponent<PositionComponent>(entity);
                        if (playerPos is not null)
                        {
                            isctx.roomID = playerPos.roomId;
                            isctx.x = playerPos.x;
                            isctx.y = playerPos.y;
                        }
                        ItemScriptResult res = ctx.scripts.ExecuteItemScript(onUnequip, "on_execute", isctx);
                        if (res.message.Length > 0)
                        {
                            ClientComponent? clientComp = ctx.registry.GetComponent<ClientComponent>(entity);
                            if (clientComp is not null && clientComp.client is not null)
                            {
                                clientComp.client.QueueMessage(res.message);
                            }
                        }
                        if (res.cancelUnequip)
                            cancel = true;
                    }
                }

                if (cancel)
                {
                    // Revert: restore the slot, take the item back out of inventory.
                    equipment.slots[targetSlot] = itemID;
                    inventory.items.Remove(itemID);
                }
                else
                {
                    RevokeSkillAliases(ctx, entity, itemID);

                    EventContext evt = new() { data = new ItemUnequippedEventData(entity, itemID, targetSlot) };
                    ctx.eventBus!.Publish(EventType.ItemUnequipped, evt);
                    ctx.registry.AddComponent<InventoryChangedComponent>(entity);

                    RecalculateStats(entity);
                }
            }

            ctx.registry.RemoveComponent<UnequipItemIntentComponent>(entity);
        }
    }

    public void RecalculateStats(int entityID)
    {
        EquipmentComponent? equipment = ctx.registry!.GetComponent<EquipmentComponent>(entityID);
        BaseStatComponent? baseStats = ctx.registry.GetComponent<BaseStatComponent>(entityID);
        StatComponent? stats = ctx.registry.GetComponent<StatComponent>(entityID);

        if (stats is null || baseStats is null || equipment is null)
            return; // Add safety check

        // Reset to base stats
        stats.Armour = baseStats.Armour;
        stats.AttackDamage = baseStats.AttackDamage;
        stats.DamageType = baseStats.damageType;
        stats.Dexterity = baseStats.Dexterity;
        stats.Intelligence = baseStats.Intelligence;
        stats.MagicDamage = baseStats.MagicDamage;
        stats.MagicDefense = baseStats.MagicDefense;
        stats.MaxMana = baseStats.MaxMana;
        if (stats.Mana > stats.MaxMana)
        {
            stats.Mana = stats.MaxMana;
        }
        stats.MaxHealth = baseStats.MaxHealth;
        stats.Strength = baseStats.Strength;

        foreach (KeyValuePair<EquipmentSlot, int> pair in equipment.slots)
        {
            int itemID = pair.Value;
            if (itemID <= 0)
                continue; // Skip empty slots

            // Check if the item has Armour
            ArmourComponent? armour = ctx.registry.GetComponent<ArmourComponent>(itemID);
            if (armour is not null)
            {
                stats.Armour += armour.defense;
                stats.MagicDefense += armour.magicDefense;
            }

            // loop through sockets when implemented
            // check if the item has synergy bonuses
            // #TODO

            StatModifierComponent? mods = ctx.registry.GetComponent<StatModifierComponent>(itemID);
            if (mods is not null)
            {
                foreach (KeyValuePair<string, int> mod in mods.modifiers)
                {
                    ApplyStatBonus(stats, mod.Key, mod.Value);
                }
            }
        }

        PowerCalculator.RecalculateDerivedStats(ctx.registry, entityID);
    }
}
