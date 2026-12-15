namespace MudServer.World;

public enum MoveType
{
    NoMove,
    MicroMove,
    MacroMove
}

public sealed class WorldManager
{
    public World world;
    public Registry registry;

    public WorldManager(World w, Registry reg)
    {
        world = w;
        registry = reg;
    }

    private EntityID GetRoomEntity(int roomId)
    {
        foreach (EntityID entity in registry.view<RoomIdentityComponent>().ToArray())
        {
            RoomIdentityComponent? identity = registry.GetComponent<RoomIdentityComponent>(entity);
            if (identity is not null && identity.roomId == roomId)
            {
                return entity;
            }
        }
        return 0;
    }

    public RoomLayoutComponent? GetRoomLayout(int roomId)
    {
        EntityID roomEntity = GetRoomEntity(roomId);
        if (roomEntity == 0) return null;
        return registry.GetComponent<RoomLayoutComponent>(roomEntity);
    }

    public RoomExitsComponent? GetRoomExits(int roomId)
    {
        EntityID roomEntity = GetRoomEntity(roomId);
        if (roomEntity == 0) return null;
        return registry.GetComponent<RoomExitsComponent>(roomEntity);
    }

    public RoomSpawnComponent? GetRoomSpawn(int roomId)
    {
        EntityID roomEntity = GetRoomEntity(roomId);
        if (roomEntity == 0) return null;
        return registry.GetComponent<RoomSpawnComponent>(roomEntity);
    }

    public int AttemptMove(ref Direction dir, PositionComponent pos, int EntityId)
    {
        RoomLayoutComponent? currentRoomLayout = GetRoomLayout(pos.roomId);
        if (currentRoomLayout is null)
        {
            Console.Out.WriteLine($"Error: Player is in a void (Room ID {pos.roomId} does not exist).");
            return (int)MoveType.NoMove;
        }

        // --- PHASE 1: MICRO MOVEMENT (Grid Logic) ---
        if (currentRoomLayout.width > 0 && currentRoomLayout.height > 0)
        {
            int targetX = pos.x;
            int targetY = pos.y;

            switch (dir)
            {
                case Direction.North: targetY--; break;
                case Direction.South: targetY++; break;
                case Direction.East: targetX++; break;
                case Direction.West: targetX--; break;
            }

            if (currentRoomLayout.IsValidCoord(targetX, targetY))
            {
                if (CanMoveTo(pos.roomId, targetX, targetY))
                {
                    pos.x = targetX;
                    pos.y = targetY;
                    return (int)MoveType.MicroMove;
                }
                else
                {
                    return (int)MoveType.MacroMove;
                }
            }
            else
            {
                if (HandleMacroMove(EntityId, dir, pos, pos.roomId))
                    return (int)MoveType.MacroMove;
            }
        }

        // --- PHASE 2: MACRO MOVEMENT (Abstract Room or Fallthrough) ---
        if (HandleMacroMove(EntityId, dir, pos, pos.roomId))
            return (int)MoveType.MacroMove;
        return (int)MoveType.NoMove;
    }

    public bool HandleMacroMove(int entityId, Direction dir, PositionComponent pos, int currentRoomId)
    {
        RoomExitsComponent? exitsComponent = GetRoomExits(currentRoomId);

        if (exitsComponent is null)
        {
            return false;
        }

        RoomExit? exit = exitsComponent.GetExit(dir);
        if (exit is null)
        {
            return false;
        }

        RoomSpawnComponent? targetSpawn = GetRoomSpawn(exit.targetRoomId);
        if (targetSpawn is null && (exit.destX < 0 || exit.destY < 0))
        {
            return false;
        }

        pos.roomId = exit.targetRoomId;

        if (exit.destX >= 0 && exit.destY >= 0)
        {
            pos.x = exit.destX;
            pos.y = exit.destY;
        }
        else if (targetSpawn is not null)
        {
            pos.x = targetSpawn.spawnX;
            pos.y = targetSpawn.spawnY;
        }
        else
        {
            pos.x = 0;
            pos.y = 0;
        }

        return true;
    }

    public bool AttemptTeleport(PositionComponent pos, int roomId)
    {
        if (roomId == -1) return false;

        RoomSpawnComponent? spawn = GetRoomSpawn(roomId);
        if (spawn is null) return false;

        pos.roomId = roomId;
        pos.x = spawn.spawnX;
        pos.y = spawn.spawnY;

        return true;
    }

    public bool CanMoveTo(int roomId, int x, int y)
    {
        RoomLayoutComponent? layout = GetRoomLayout(roomId);
        if (layout is null) return false;

        if (layout.IsWall(x, y)) return false;

        EntityID roomEntity = GetRoomEntity(roomId);
        RoomIdentityComponent? identity = roomEntity != 0
            ? registry.GetComponent<RoomIdentityComponent>(roomEntity)
            : null;
        string? regionId = identity is not null && identity.regionId.Length > 0 ? identity.regionId : null;
        char terrainChar = (char)layout.GetTerrain(x, y);
        TerrainDef terrain = TerrainDefs.GetTerrainFor(terrainChar, regionId);
        return !terrain.blocks_move;
    }

    public bool PutPlayerInRoom(int roomId, PositionComponent position)
    {
        RoomSpawnComponent? spawn = GetRoomSpawn(roomId);

        if (spawn is not null)
        {
            position.x = spawn.spawnX;
            position.y = spawn.spawnY;
            position.roomId = roomId;
            return true;
        }

        return false;
    }
}
