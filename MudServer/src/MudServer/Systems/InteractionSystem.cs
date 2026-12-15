using NLua;

namespace MudServer.Systems;

public sealed class InteractionSystem
{
    public GameContext ctx;

    public InteractionSystem(GameContext g)
    {
        ctx = g;
    }

    public static RoomRulesComponent? FindRoomRulesComponent(Registry registry, int roomId)
    {
        foreach (EntityID e in registry.view<RoomIdentityComponent>())
        {
            RoomIdentityComponent? id = registry.GetComponent<RoomIdentityComponent>(e);
            if (id is not null && id.roomId == roomId)
            {
                return registry.GetComponent<RoomRulesComponent>(e);
            }
        }
        return null;
    }

    // Snapshot: each loop removes the iterated component type.
    public void run()
    {
        // Handle pickup item intents
        foreach (EntityID entity in ctx.registry!.view<PickupItemIntentComponent>().ToArray())
        {
            PickupItemIntentComponent? intent = ctx.registry.GetComponent<PickupItemIntentComponent>(entity);
            if (intent is null) continue;

            InventoryComponent? inventory = ctx.registry.GetComponent<InventoryComponent>(entity);
            ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(entity);

            // Ensure the entity has the necessary components.
            if (inventory is null || client is null)
            {
                ctx.registry.RemoveComponent<PickupItemIntentComponent>(entity);
                continue;
            }

            if (inventory.items.Count < inventory.max_slots)
            {
                inventory.items.Add(intent.itemID);
                client.client!.QueueMessage("Item added. Inventory space left: " + (inventory.max_slots - inventory.items.Count) + ". Use 'inventory' to view.");

                // Remove the item from the world by removing its position.
                if (ctx.registry.HasComponent<PositionComponent>(intent.itemID))
                {
                    ctx.registry.RemoveComponent<PositionComponent>(intent.itemID);
                }

                // Mark player as dirty to sync client.
                ctx.registry.AddComponent<PositionChangedComponent>(entity);
                ctx.registry.AddComponent<PlayerDirtyComponent>(entity);
            }
            else
            {
                client.client!.QueueMessage("Inventory Full");
            }

            // Remove the intent now that it has been handled.
            ctx.registry.RemoveComponent<PickupItemIntentComponent>(entity);
        }

        // Handle drop item intents
        foreach (EntityID entity in ctx.registry.view<DropItemIntentComponent>().ToArray())
        {
            DropItemIntentComponent? intent = ctx.registry.GetComponent<DropItemIntentComponent>(entity);
            if (intent is null)
            {
                ctx.registry.RemoveComponent<DropItemIntentComponent>(entity);
                continue;
            }

            PositionComponent? playerPos = ctx.registry.GetComponent<PositionComponent>(entity);
            ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(entity);
            if (playerPos is null || client is null)
            {
                ctx.registry.RemoveComponent<DropItemIntentComponent>(entity);
                continue;
            }

            RoomRulesComponent? roomRules = FindRoomRulesComponent(ctx.registry, playerPos.roomId);
            if (roomRules is not null && !roomRules.allowDrop)
            {
                client.client!.QueueMessage("You can't drop anything here.");
                ctx.registry.RemoveComponent<DropItemIntentComponent>(entity);
                continue;
            }
            if (roomRules is not null && roomRules.maxItemsOnGround >= 0)
            {
                int count = 0;
                foreach (EntityID e in ctx.registry.view<PositionComponent>())
                {
                    PositionComponent? p2 = ctx.registry.GetComponent<PositionComponent>(e);
                    if (p2 is not null && p2.roomId == playerPos.roomId) count++;
                }
                if (count >= roomRules.maxItemsOnGround)
                {
                    client.client!.QueueMessage("There's no room to drop that here.");
                    ctx.registry.RemoveComponent<DropItemIntentComponent>(entity);
                    continue;
                }
            }

            // Remove from inventory if present.
            InventoryComponent? inv = ctx.registry.GetComponent<InventoryComponent>(entity);
            inv?.items.Remove(intent.itemID);
            // Defensive: also clear any equipment slot holding this item.
            // Unequip intent should have already run, but order is not guaranteed.
            EquipmentComponent? equip = ctx.registry.GetComponent<EquipmentComponent>(entity);
            if (equip is not null)
            {
                List<EquipmentSlot> held = new();
                foreach (KeyValuePair<EquipmentSlot, int> pair in equip.slots)
                {
                    if (pair.Value == intent.itemID) held.Add(pair.Key);
                }
                foreach (EquipmentSlot slot in held)
                {
                    equip.slots.Remove(slot);
                }
            }

            // Place item on the ground at the player's tile.
            if (ctx.registry.HasComponent<PositionComponent>(intent.itemID))
            {
                PositionComponent? itemPos = ctx.registry.GetComponent<PositionComponent>(intent.itemID);
                if (itemPos is not null)
                {
                    itemPos.x = playerPos.x;
                    itemPos.y = playerPos.y;
                    itemPos.roomId = playerPos.roomId;
                }
            }
            else
            {
                ctx.registry.AddComponent(intent.itemID, new PositionComponent { x = playerPos.x, y = playerPos.y, roomId = playerPos.roomId });
            }

            // Lua hook: per-item on_drop script (cancellable).
            bool cancel = false;
            if (ctx.scripts is not null)
            {
                ScriptComponent? scriptComp = ctx.registry.GetComponent<ScriptComponent>(intent.itemID);
                if (scriptComp is not null && scriptComp.scripts_path.TryGetValue("on_drop", out string? onDrop) && onDrop.Length > 0)
                {
                    ItemScriptContext isctx = new()
                    {
                        userID = entity,
                        itemID = intent.itemID,
                        roomID = playerPos.roomId,
                        x = playerPos.x,
                        y = playerPos.y
                    };
                    ItemComponent? itemC = ctx.registry.GetComponent<ItemComponent>(intent.itemID);
                    if (itemC is not null) isctx.itemTemplateID = itemC.templateName;
                    ItemScriptResult res = ctx.scripts.ExecuteItemScript(onDrop, "on_execute", isctx);
                    if (res.message.Length > 0)
                    {
                        client.client!.QueueMessage(res.message);
                    }
                    if (res.cancelDrop) cancel = true;
                }
            }

            if (cancel)
            {
                // Revert: remove the ground position, push back to inventory.
                ctx.registry.RemoveComponent<PositionComponent>(intent.itemID);
                inv?.items.Add(intent.itemID);
                ctx.registry.RemoveComponent<DropItemIntentComponent>(entity);
                continue;
            }

            EventContext evt = new() { data = new ItemDroppedEventData(entity, intent.itemID, playerPos.roomId) };
            ctx.eventBus!.Publish(EventType.ItemDropped, evt);

            ctx.registry.AddComponent<InventoryChangedComponent>(entity);
            ctx.registry.AddComponent<PlayerDirtyComponent>(entity);

            ctx.registry.RemoveComponent<DropItemIntentComponent>(entity);
        }

        // Handle interactable intents
        foreach (EntityID entity in ctx.registry.view<InteractableIntentComponent>().ToArray())
        {
            InteractableIntentComponent? intent = ctx.registry.GetComponent<InteractableIntentComponent>(entity);
            if (intent is null) continue;

            ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(entity);
            if (client is null)
            {
                ctx.registry.RemoveComponent<InteractableIntentComponent>(entity);
                continue;
            }

            InteractableComponent? inter = ctx.registry.GetComponent<InteractableComponent>(intent.interactEntityId);
            ScriptComponent? scriptComp = ctx.registry.GetComponent<ScriptComponent>(intent.interactEntityId);
            PositionComponent? posComp = ctx.registry.GetComponent<PositionComponent>(intent.interactEntityId);
            if (inter is null || posComp is null)
            {
                client.client!.QueueMessage("You cannot interact with that.");
                ctx.registry.RemoveComponent<InteractableIntentComponent>(entity);
                continue;
            }
            if (scriptComp is null)
            {
                client.client!.QueueMessage("That object is not interactive.");
                ctx.registry.RemoveComponent<InteractableIntentComponent>(entity);
                continue;
            }
            string scriptPath = scriptComp.scripts_path.TryGetValue("on_use", out string? onUse) ? onUse : "";
            if (scriptPath.Length == 0)
            {
                client.client!.QueueMessage("That object is not interactive.");
                ctx.registry.RemoveComponent<InteractableIntentComponent>(entity);
                continue;
            }

            InteractableContext context = new()
            {
                interactableID = intent.interactEntityId,
                userID = entity,
                roomID = posComp.roomId,
                x = posComp.x,
                y = posComp.y,
                action = intent.action,
                parameters = intent.parameters
            };

            InteractableResult result = ctx.scripts!.ExecuteInteractableScript(scriptPath, "on_use", context);

            if (result.success)
            {
                // Send message to user
                if (result.message.Length > 0)
                {
                    client.client!.QueueMessage(result.message);
                }

                // Send message to room (if different from user message)
                if (result.roomMessage.Length > 0)
                {
                    // TODO: Send to all players in room except the user
                    // This would require a room messaging system
                }

                // Handle specific action types
                HandleInteractableResult(entity, result);
            }
            else
            {
                client.client!.QueueMessage("You cannot do that right now.");
            }

            // Remove the intent now that it has been handled
            ctx.registry.RemoveComponent<InteractableIntentComponent>(entity);
        }
    }

    private void HandleInteractableResult(int userEntityID, InteractableResult result)
    {
        switch (result.actionType[0])  // Simple switch on first character for performance
        {
            case 't': // "teleport"
                if (result.actionType == "teleport" && result.targetRoomID != -1)
                {
                    PositionComponent? pos = ctx.registry!.GetComponent<PositionComponent>(userEntityID);
                    if (pos is not null && ctx.worldManager is not null)
                    {
                        ctx.worldManager.AttemptTeleport(pos, result.targetRoomID);
                        ctx.registry.AddComponent<PositionChangedComponent>(userEntityID);
                    }
                }
                break;

            case 's': // "spawn_item"
                if (result.actionType == "spawn_item" && result.spawnItemID.Length > 0)
                {
                    // Use item factory to spawn the item
                    if (ctx.factories is not null)
                    {
                        PositionComponent? userPos = ctx.registry!.GetComponent<PositionComponent>(userEntityID);
                        if (userPos is not null)
                        {
                            int spawnX = (result.spawnX != -1) ? result.spawnX : userPos.x;
                            int spawnY = (result.spawnY != -1) ? result.spawnY : userPos.y;
                            ctx.factories.items.CreateItem(
                                result.spawnItemID,
                                new JsonObject(),
                                spawnX,
                                spawnY,
                                userPos.roomId
                            );
                        }
                    }
                }
                break;

            case 'h': // "heal_player"
                if (result.actionType == "heal_player")
                {
                    StatComponent? stats = ctx.registry!.GetComponent<StatComponent>(userEntityID);
                    if (stats is not null && result.targetX > 0) // Using targetX as heal amount
                    {
                        stats.Health = Math.Min(stats.Health + result.targetX, stats.MaxHealth);
                        ctx.registry.AddComponent<VitalsChangedComponent>(userEntityID);
                    }
                }
                break;

            case 'e': // "trigger_event"
                if (result.actionType == "trigger_event" && result.eventName.Length > 0)
                {
                    // Trigger the event through the script system
                    LuaTable eventData = ctx.scripts!.NewTable();
                    eventData["event_name"] = result.eventName;
                    eventData["user_id"] = userEntityID;

                    // Add event parameters
                    for (int i = 0; i < result.eventParams.Count; ++i)
                    {
                        eventData["param_" + i] = result.eventParams[i];
                    }

                    ctx.scripts.dispatch_event(result.eventName, eventData);
                }
                break;
        }
    }
}
