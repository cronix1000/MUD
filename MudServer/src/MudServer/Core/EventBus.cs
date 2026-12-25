using Callback = System.Action<MudServer.Core.EventContext>;

namespace MudServer.Core;

public enum EventType
{
    None = 0,
    RoomEntered,
    EntityMoved,
    PlayerJoined,
    CombatHit,
    ItemEquipped,
    ItemUnequipped,
    ItemDropped,
    XpGain,
    LevelUp,
    QuestAccept,
    QuestObjectiveProgress,
    QuestComplete,
    FactionChange,
    SkillLevelUp,
    EntityDeath,
    PlayerMoved,
    PartyLeaderMoved,
    PlayerShouted,
    PlayerSaid,
    PlayerWhispered,
    PlayerNewbieChatted,
}

public abstract record EventData;

public sealed record PlayerSaidEventData(int EntityID, int roomID, string message) : EventData;

public sealed record PlayerNewbieChattedEventData(int EntityID, string message) : EventData;

public sealed record PlayerWhisperedEventData(int EntityID, int targetID, string message)
    : EventData;

public sealed record PlayerShoutedEventData(int EntityID, string message) : EventData;

public sealed record PartyLeaderMovedEventData(int EntityID) : EventData;

public sealed record RoomEventData(int EntityID, int RoomID) : EventData;

public sealed record PlayerMovedEventData(int EntityID, int RoomID, int x, int y) : EventData;

// Data specific to fighting
public sealed record CombatEventData(int attackerID, int victimID) : EventData;

// Data specific to chatting
public sealed record ChatEventData(int senderID, string message) : EventData;

public sealed record PlayerEventData(int player, string name) : EventData;

public sealed record ItemEquippedEventData(int player, int itemId, EquipmentSlot slot) : EventData;

public sealed record ItemUnequippedEventData(int player, int itemId, EquipmentSlot slot)
    : EventData;

public sealed record ItemDroppedEventData(int player, int itemId, int roomId) : EventData;

public sealed record PlayerLoggedInData(int playerID, string playerName, int permissionLevel)
    : EventData;

public sealed record XpGainEventData(int playerID, int amount, string source) : EventData;

public sealed record LevelUpEventData(int playerID, int newLevel) : EventData;

public sealed record QuestEventData(int playerID, string questId, string objectiveId, int count)
    : EventData;

public sealed record FactionChangeEventData(
    int playerID,
    string factionId,
    int oldStanding,
    int newStanding
) : EventData;

public sealed record SkillLevelUpEventData(int playerID, string skillKey, int newLevel) : EventData;

public sealed record EntityDeathEventData(int killerID, int victimID, int skillID) : EventData;

public sealed class EventContext
{
    public EventData? data;
}

public sealed class EventBus
{
    // A map of: EventType -> List of Listeners
    private readonly Dictionary<EventType, List<Callback>> subscribers = new();
    private readonly Queue<(Callback Callback, EventContext Context)> deferredCalls = new();

    // Systems "Subscribe" to listen for events
    public void Subscribe(EventType type, Callback callback)
    {
        if (!subscribers.TryGetValue(type, out List<Callback>? callbacks))
        {
            callbacks = new List<Callback>();
            subscribers[type] = callbacks;
        }
        callbacks.Add(callback);
    }

    // Systems "Publish" events when things happen
    public void Publish(EventType type, EventContext ctx, bool deferred = false)
    {
        if (!subscribers.TryGetValue(type, out List<Callback>? callbacks))
        {
            return;
        }

        int count = callbacks.Count;
        for (int i = 0; i < count; i++)
        {
            Callback callback = callbacks[i];
            if (deferred)
            {
                // Store it for later
                deferredCalls.Enqueue((callback, new EventContext { data = ctx.data }));
            }
            else
            {
                callback(ctx);
            }
        }
    }

    // delayed events that get called at the end of the tick
    public void CallDefferedCalls()
    {
        while (deferredCalls.Count > 0)
        {
            (Callback callback, EventContext context) = deferredCalls.Dequeue();
            callback(context);
        }
    }
}
