using System.Text;

namespace MudServer.Systems;

public sealed class NetworkSyncSystem
{
    private GameContext ctx;
    private float promptTimer = 0.0f;

    public NetworkSyncSystem(GameContext c)
    {
        ctx = c;
    }

    private static bool TerrainBlocksSight(RoomLayoutComponent layout, string regionId, int x, int y)
    {
        int terrainId = layout.GetTerrain(x, y);
        TerrainDef def = TerrainDefs.GetTerrainFor((char)terrainId, regionId.Length == 0 ? null : regionId);
        return def.blocks_sight;
    }

    // Bresenham line-of-sight: any cell strictly between from and to that blocks
    // sight hides the target. Adjacent cells are always visible.
    private static bool HasLineOfSight(RoomLayoutComponent layout, string regionId, int fromX, int fromY, int toX, int toY)
    {
        if (fromX < 0 || fromY < 0 || fromX >= layout.width || fromY >= layout.height) return true;
        int dx = toX > fromX ? toX - fromX : fromX - toX;
        int dy = toY > fromY ? toY - fromY : fromY - toY;
        if (dx + dy <= 1) return true;
        int sx = toX > fromX ? 1 : -1;
        int sy = toY > fromY ? 1 : -1;
        int err = dx - dy;
        int x = fromX;
        int y = fromY;
        while (x != toX || y != toY)
        {
            int e2 = 2 * err;
            if (e2 > -dy) { err -= dy; x += sx; }
            if (e2 < dx) { err += dx; y += sy; }
            if (x == toX && y == toY) break;
            if (!layout.IsValidCoord(x, y)) return false;
            if (TerrainBlocksSight(layout, regionId, x, y)) return false;
        }
        return true;
    }

    public void Run(float dt)
    {
        // Snapshot: the loop removes the iterated component type.
        foreach (EntityID id in ctx.registry!.view<VitalsChangedComponent>().ToArray())
        {
            ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(id);
            if (client is not null && client.client is not null)
            {
                PromptTicker.SendPrompt(client.client, ctx.registry.GetComponent<StatComponent>(id));
            }
            ctx.registry.RemoveComponent<VitalsChangedComponent>(id);
        }

        promptTimer += dt;
        if (promptTimer >= PromptTicker.INTERVAL_SECONDS)
        {
            promptTimer = 0.0f;
            const int REGEN_PER_TICK = 1;
            foreach (EntityID id in ctx.registry.view<ClientComponent>())
            {
                ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(id);
                StatComponent? stats = ctx.registry.GetComponent<StatComponent>(id);
                if (client is null || client.client is null || stats is null)
                {
                    continue;
                }

                if (stats.Health > 0 && stats.Health < stats.MaxHealth)
                {
                    stats.Health = Math.Min(stats.Health + REGEN_PER_TICK, stats.MaxHealth);
                }
                if (stats.MaxMana > 0 && stats.Mana < stats.MaxMana)
                {
                    stats.Mana = Math.Min(stats.Mana + REGEN_PER_TICK, stats.MaxMana);
                }
                PromptTicker.SendPrompt(client.client, stats);
            }
        }

        // Process entities whose position has changed.
        // Snapshot: the loop removes the iterated component type.
        foreach (EntityID id in ctx.registry.view<PositionChangedComponent>().ToArray())
        {
            ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(id);
            if (client is not null)
            {
                SendLook(client.client!);
            }
            // Remove the tag component now that it has been processed.
            ctx.registry.RemoveComponent<PositionChangedComponent>(id);
        }

        // Process entities that have just logged in.
        // Snapshot: the loop removes the iterated component type.
        foreach (EntityID id in ctx.registry.view<PlayerLoginComponent>().ToArray())
        {
            ctx.registry.RemoveComponent<PlayerLoginComponent>(id);
        }
    }

    public void SendMapUpdate(ClientConnection client)
    {
        PositionComponent? pos = ctx.registry!.GetComponent<PositionComponent>(client.playerEntityID);

        if (pos is null) return;

        int radius = 2; _ = radius;
        List<string> gridRows = new();
    }

    public void SendLook(ClientConnection client)
    {
        // 1. Get Data
        PositionComponent? playerPos = ctx.registry!.GetComponent<PositionComponent>(client.playerEntityID);
        if (playerPos is null) return;

        // Get room layout component
        RoomLayoutComponent? roomLayout = ctx.worldManager!.GetRoomLayout(playerPos.roomId);
        if (roomLayout is null) return;

        int roomWidth = roomLayout.width;
        int roomHeight = roomLayout.height;

        string lookupRegionId = "";
        foreach (EntityID id in ctx.registry.view<RoomIdentityComponent>())
        {
            RoomIdentityComponent? ident = ctx.registry.GetComponent<RoomIdentityComponent>(id);
            if (ident is not null && ident.roomId == playerPos.roomId)
            {
                lookupRegionId = ident.regionId;
                break;
            }
        }

        // Create an overlay grid to place entities on.
        EntityID[][] overlayIds = new EntityID[roomHeight][];
        VisualComponent?[][] overlayVis = new VisualComponent?[roomHeight][];
        for (int y = 0; y < roomHeight; y++)
        {
            overlayIds[y] = new EntityID[roomWidth];
            overlayVis[y] = new VisualComponent?[roomWidth];
        }

        // Iterate the smaller of the two views, checking for the other component.
        List<EntityID> pos_entities = ctx.registry.view<PositionComponent>();
        List<EntityID> vis_entities = ctx.registry.view<VisualComponent>();
        List<EntityID> smaller_view = (pos_entities.Count < vis_entities.Count) ? pos_entities : vis_entities;
        bool largerIsVisual = (pos_entities.Count < vis_entities.Count);

        foreach (EntityID id in smaller_view)
        {
            bool has_other_component = largerIsVisual
                ? ctx.registry.HasComponent<VisualComponent>(id)
                : ctx.registry.HasComponent<PositionComponent>(id);

            if (has_other_component)
            {
                PositionComponent? entPos = ctx.registry.GetComponent<PositionComponent>(id);
                VisualComponent? entVis = ctx.registry.GetComponent<VisualComponent>(id);

                // Only process if they are in the current room.
                if (entPos!.roomId == playerPos.roomId)
                {
                    if (entPos.x >= 0 && entPos.x < roomWidth && entPos.y >= 0 && entPos.y < roomHeight)
                    {
                        overlayIds[entPos.y][entPos.x] = id;
                        overlayVis[entPos.y][entPos.x] = entVis;
                    }
                }
            }
        }

        StringBuilder text = new();
        List<string> gridRows = new();
        string lastColor = "";

        // 3. Loop through the room tiles and draw them.
        for (int y = 0; y < roomHeight; y++)
        {
            string row = "";
            for (int x = 0; x < roomWidth; x++)
            {
                if (!HasLineOfSight(roomLayout, lookupRegionId, playerPos.x, playerPos.y, x, y))
                {
                    row += "   ";
                    continue;
                }
                string currentColor;
                string symbol;

                // 1. Determine which symbol to use (entity or terrain).
                VisualComponent? overlay = overlayVis[y][x];
                if (overlay is not null)
                {
                    if (overlay.color != "")
                        currentColor = overlay.color;
                    else
                        currentColor = "";
                    symbol = overlay.symbol;
                    VisualStateComponent? vstate = ctx.registry.GetComponent<VisualStateComponent>(overlayIds[y][x]);
                    int visualState = vstate is not null ? vstate.state : 0;
                    if (visualState == 1 && overlay.secondarySymbol.Length > 0)
                        symbol = overlay.secondarySymbol;
                    else if (visualState == 2 && overlay.tertiarySymbol.Length > 0)
                        symbol = overlay.tertiarySymbol;
                }
                else
                {
                    // Get terrain from layout component
                    int terrainId = roomLayout.GetTerrain(x, y);

                    // Look up terrain in global terrain map by char symbol
                    char terrainChar = (char)terrainId;
                    TerrainDef type = TerrainDefs.GetTerrainFor(terrainChar, lookupRegionId.Length == 0 ? null : lookupRegionId);

                    currentColor = type.color + type.bg_color;
                    symbol = type.symbol.ToString();
                }

                // 2. Handle Color Transitions to optimize output.
                if (currentColor != lastColor)
                {
                    row += currentColor;
                    lastColor = currentColor;
                }

                // 3. Add padding to ensure consistent tile width.
                row += symbol;
                int glyphCells = symbol.Length == 0 ? 0 : 1;
                int paddingNeeded = 3 - glyphCells;
                for (int i = 0; i < paddingNeeded; i++)
                {
                    row += ' ';
                }
            }
            row += "&w"; // Reset color at end of row.
            lastColor = "&w";
            gridRows.Add(row);
        }

        text.Append("\r\n"); // Space between room description and map.
        foreach (string line in gridRows)
        {
            text.Append(line).Append("\r\n");
        }

        client.QueueMessage(TextHelperFunctions.Colorize(text.ToString()));
    }
}
