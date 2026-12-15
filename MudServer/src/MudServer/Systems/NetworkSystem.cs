namespace MudServer.Systems;

public sealed class NetworkSystem
{
    private GameContext ctx;

    public NetworkSystem(GameContext gc)
    {
        ctx = gc;
    }

    public void SetupListeners()
    {
        ctx.eventBus!.Subscribe(EventType.RoomEntered, ectx =>
        {
            if (ectx.data is not RoomEventData data) return;

            EntityID roomEntity = 0;
            RoomIdentityComponent? roomIdentity = null;
            foreach (EntityID roomEnt in ctx.registry!.view<RoomIdentityComponent>())
            {
                RoomIdentityComponent? identity = ctx.registry.GetComponent<RoomIdentityComponent>(roomEnt);
                if (identity is not null && identity.roomId == data.RoomID)
                {
                    roomEntity = roomEnt;
                    roomIdentity = identity;
                    break;
                }
            }

            ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(data.EntityID);

            if (client is not null && client.client is not null && roomIdentity is not null)
            {
                List<string> exitNames = new();
                Direction[] dirOrder =
                {
                    Direction.North, Direction.South, Direction.East,
                    Direction.West, Direction.Up, Direction.Down
                };
                RoomExitsComponent? exits = ctx.registry.GetComponent<RoomExitsComponent>(roomEntity);
                if (exits is not null)
                {
                    foreach (Direction dir in dirOrder)
                    {
                        if (exits.HasExit(dir)) exitNames.Add(DirectionUtils.DirectionToString(dir));
                    }
                }

                JsonObject roomInfo = new()
                {
                    ["num"] = data.RoomID,
                    ["name"] = roomIdentity.name,
                    ["desc"] = roomIdentity.description,
                    ["terrain"] = "city",
                    ["region"] = roomIdentity.regionId,
                    ["zone"] = roomIdentity.zoneId,
                    ["zoneName"] = roomIdentity.zoneName
                };
                JsonArray exitsArray = new();
                foreach (string exitName in exitNames)
                {
                    exitsArray.Add(exitName);
                }
                roomInfo["exits"] = exitsArray;

                string exitsLine = "";
                if (exitNames.Count > 0)
                {
                    exitsLine = "Exits: ";
                    for (int i = 0; i < exitNames.Count; ++i)
                    {
                        if (i > 0) exitsLine += ", ";
                        exitsLine += exitNames[i];
                    }
                    exitsLine += "\r\n";
                }

                GameMessage msg = new();
                msg.type = Gmcp.Room_Info;
                msg.consoleText = "&w" + roomIdentity.name + "&w\r\n" + roomIdentity.description + "\r\n" + exitsLine;
                msg.jsonData = roomInfo.ToJsonString();
                client.QueueGameMessage(msg);
            }
        });

        ctx.eventBus.Subscribe(EventType.PlayerJoined, ectx =>
        {
            if (ectx.data is not PlayerLoggedInData data) return;

            ClientComponent? client = ctx.registry!.GetComponent<ClientComponent>(data.playerID);

            if (client is not null)
            {
                GameMessage msg = new();
                msg.type = Gmcp.Command_List;
                PermissionLevel level = (PermissionLevel)data.permissionLevel;
                msg.jsonData = ctx.commandRegistry!.GetCommandListJson(level).ToJsonString();
                client.QueueGameMessage(msg);
            }
        });
    }

    public void FlushQueues()
    {
        foreach (EntityID entityID in ctx.registry!.view<ClientComponent>())
        {
            ClientComponent? clientComp = ctx.registry.GetComponent<ClientComponent>(entityID);
            if (clientComp is null || clientComp.client is null) continue;

            if (!clientComp.HasPendingMessages()) continue;

            foreach (GameMessage msg in clientComp.messageQueue)
            {
                SendToTerminalClient(clientComp.client, clientComp, msg);
            }

            clientComp.ClearMessageQueue();
        }
    }

    public void SendCommandList(EntityID playerId)
    {
        ClientComponent? clientComp = ctx.registry!.GetComponent<ClientComponent>(playerId);
        if (clientComp is null || clientComp.client is null) return;

        PermissionLevel playerPerm = PermissionLevel.Guest;
        if (ctx.commandRegistry is not null)
        {
            playerPerm = ctx.commandRegistry.GetPlayerPermission(playerId);
        }

        JsonNode cmdList = BuildCommandListJson(playerPerm);

        GameMessage msg = new();
        msg.type = Gmcp.Command_List;
        msg.consoleText = "[Available commands loaded]\r\n";
        msg.jsonData = cmdList.ToJsonString();

        clientComp.QueueGameMessage(msg);
    }

    private void SendToTerminalClient(ClientConnection client, ClientComponent? clientComp, GameMessage msg)
    {
        if (msg.consoleText.Length > 0)
        {
            client.QueueMessage(TextHelperFunctions.Colorize(msg.consoleText));
        }

        if (msg.jsonData.Length == 0 || msg.jsonData == "{}") return;

        if (clientComp == null) return;
        if (!client.hasGMCP) return;
        if (!client.isSubscribed(msg.type)) return;

        OutboundPacket gmcpPacket = new()
        {
            data = Telnet.buildGMCPSubneg(msg.type, msg.jsonData),
            escapeTelnet = false
        };
        client.QueueOutbound(gmcpPacket);
    }

    private JsonNode BuildCommandListJson(PermissionLevel playerPerm)
    {
        JsonArray result = new();

        if (ctx.commandRegistry is null) return result;

        result = ctx.commandRegistry.GetCommandListJson(playerPerm);

        return result;
    }
}
