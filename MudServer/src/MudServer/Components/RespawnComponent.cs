namespace MudServer.Components;

// RespawnComponent is attached to SPAWN POINT entities (not mobs themselves)
// A spawn point tracks where and when to spawn a mob
public sealed class RespawnComponent
{
    public string templateId = "";
    public float respawnTimer = 30.0f;
    public float timeRemaining = 0.0f;
    public int spawnX = 0;
    public int spawnY = 0;
    public int spawnRoomId = -1;
    public int currentEntityId = -1;
    public bool hasLivingMob = false;
}
