namespace MudServer.Systems;

public sealed class MovementSystem
{
    private GameContext ctx;

    public MovementSystem(GameContext c)
    {
        ctx = c;
    }

    public void SetupListeners() { }

    public void MovementSystemRun()
    {
        // The `view` gives us a list of all entities with a MoveIntentComponent.
        // This is much more efficient as it allows us to iterate over tightly packed data.
        // Snapshot: the loop removes the iterated component type.
        foreach (EntityID entityId in ctx.registry!.view<MoveIntentComponent>().ToArray())
        {
            MoveIntentComponent? intent = ctx.registry.GetComponent<MoveIntentComponent>(entityId);
            PositionComponent? posComponent = ctx.registry.GetComponent<PositionComponent>(
                entityId
            );

            if (posComponent is null || intent is null)
                continue;

            bool moved = false;

            // Portal logic...
            foreach (EntityID portalId in ctx.registry.view<PortalComponent>())
            {
                PositionComponent? portalPos = ctx.registry.GetComponent<PositionComponent>(
                    portalId
                );
                if (
                    portalPos is not null
                    && portalPos.roomId == posComponent.roomId
                    && portalPos.x == posComponent.x
                    && portalPos.y == posComponent.y
                )
                {
                    PortalComponent? portal = ctx.registry.GetComponent<PortalComponent>(portalId);
                    if (
                        portal is not null
                        && TextHelperFunctions.StringToDirection(portal.direction_command)
                            == intent.direction
                    )
                    {
                        Direction dir = intent.direction;
                        ctx.worldManager!.AttemptMove(ref dir, posComponent, entityId);
                        moved = true;
                        break;
                    }
                }
            }

            if (!moved)
            {
                Direction dir = intent.direction;
                int result = ctx.worldManager!.AttemptMove(ref dir, posComponent, entityId);

                if (result == (int)MoveType.MicroMove) // Normal move
                {
                    ctx.registry.AddComponent<PositionChangedComponent>(entityId);
                    EventContext moveEvent = new()
                    {
                        data = new PlayerMovedEventData(
                            entityId,
                            posComponent.roomId,
                            posComponent.x,
                            posComponent.y
                        ),
                    };
                    ctx.eventBus!.Publish(EventType.PlayerMoved, moveEvent);
                }
                else if (result == (int)MoveType.MacroMove) // Room change
                {
                    EventContext roomEvent = new()
                    {
                        data = new RoomEventData(entityId, posComponent.roomId),
                    };
                    ctx.eventBus!.Publish(EventType.RoomEntered, roomEvent);
                    EventContext moveEvent = new()
                    {
                        data = new PlayerMovedEventData(
                            entityId,
                            posComponent.roomId,
                            posComponent.x,
                            posComponent.y
                        ),
                    };
                    ctx.eventBus!.Publish(EventType.PlayerMoved, moveEvent);

                    ctx.registry.AddComponent<PositionChangedComponent>(entityId);

                    // Get room entity for script execution
                    EntityID roomEntity = 0;
                    foreach (EntityID ent in ctx.registry.view<RoomIdentityComponent>())
                    {
                        RoomIdentityComponent? identity =
                            ctx.registry.GetComponent<RoomIdentityComponent>(ent);
                        if (identity is not null && identity.roomId == posComponent.roomId)
                        {
                            roomEntity = ent;
                            break;
                        }
                    }

                    if (roomEntity != 0)
                    {
                        ScriptComponent? script = ctx.registry.GetComponent<ScriptComponent>(
                            roomEntity
                        );
                        if (script is not null)
                        {
                            if (script.scripts_path.TryGetValue("on_enter", out string? onEnter))
                            {
                                ctx.scripts!.execute_room_hook("on_enter", onEnter, entityId, posComponent.roomId);
                            }
                        }
                    }
                }
                else // Failed move
                {
                    ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(entityId);
                    if (client is not null)
                    {
                        client.client!.QueueMessage("No Room there");
                    }
                }
            }

            // Remove the intent after it has been processed.
            ctx.registry.RemoveComponent<MoveIntentComponent>(entityId);
        }
    }
}
