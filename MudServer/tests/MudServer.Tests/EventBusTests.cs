using MudServer.Core;

namespace MudServer.Tests;

public class EventBusTests
{
    [Fact]
    public void PublishInvokesSubscribersInSubscriptionOrder()
    {
        EventBus eventBus = new();
        List<string> calls = new();
        eventBus.Subscribe(EventType.CombatHit, _ => calls.Add("first"));
        eventBus.Subscribe(EventType.CombatHit, _ => calls.Add("second"));
        eventBus.Subscribe(EventType.RoomEntered, _ => calls.Add("other"));

        eventBus.Publish(EventType.CombatHit, new EventContext { data = new CombatEventData(1, 2) });

        Assert.Equal(new[] { "first", "second" }, calls);
    }

    [Fact]
    public void PublishWithoutSubscribersIsANoOp()
    {
        EventBus eventBus = new();

        eventBus.Publish(EventType.LevelUp, new EventContext { data = new LevelUpEventData(1, 2) });
        eventBus.Publish(EventType.LevelUp, new EventContext { data = new LevelUpEventData(1, 3) }, true);
        eventBus.CallDefferedCalls();
    }

    [Fact]
    public void DeferredPublishRunsOnlyInCallDefferedCallsInPublishOrder()
    {
        EventBus eventBus = new();
        List<int> hits = new();
        eventBus.Subscribe(EventType.XpGain, ctx => hits.Add(((XpGainEventData)ctx.data!).amount));

        eventBus.Publish(EventType.XpGain, new EventContext { data = new XpGainEventData(1, 10, "a") }, true);
        eventBus.Publish(EventType.XpGain, new EventContext { data = new XpGainEventData(1, 20, "b") });
        eventBus.Publish(EventType.XpGain, new EventContext { data = new XpGainEventData(1, 30, "c") }, true);

        Assert.Equal(new[] { 20 }, hits);

        eventBus.CallDefferedCalls();

        Assert.Equal(new[] { 20, 10, 30 }, hits);

        eventBus.CallDefferedCalls();
        Assert.Equal(new[] { 20, 10, 30 }, hits);
    }

    [Fact]
    public void DeferredPublishKeepsThePayloadFromPublishTime()
    {
        EventBus eventBus = new();
        List<int> rooms = new();
        eventBus.Subscribe(EventType.RoomEntered, ctx => rooms.Add(((RoomEventData)ctx.data!).RoomID));

        EventContext ctx = new();
        ctx.data = new RoomEventData(7, 1);
        eventBus.Publish(EventType.RoomEntered, ctx, true);
        ctx.data = new RoomEventData(7, 2);

        eventBus.CallDefferedCalls();

        Assert.Equal(new[] { 1 }, rooms);
    }

    [Fact]
    public void SubscriberIgnoresOtherPayloadTypes()
    {
        EventBus eventBus = new();
        int? room = null;
        eventBus.Subscribe(EventType.RoomEntered, ctx =>
        {
            if (ctx.data is not RoomEventData data) return;
            room = data.RoomID;
        });

        eventBus.Publish(EventType.RoomEntered, new EventContext { data = new CombatEventData(1, 2) });
        Assert.Null(room);

        eventBus.Publish(EventType.RoomEntered, new EventContext { data = new RoomEventData(1, 5) });
        Assert.Equal(5, room);
    }

    [Fact]
    public void SubscriberCanPublishAnotherEventDuringDispatch()
    {
        EventBus eventBus = new();
        List<string> trail = new();
        eventBus.Subscribe(EventType.ItemEquipped, ctx =>
        {
            trail.Add("equipped");
            eventBus.Publish(EventType.XpGain, new EventContext { data = new XpGainEventData(1, 5, "equip") });
        });
        eventBus.Subscribe(EventType.XpGain, _ => trail.Add("xp"));

        eventBus.Publish(EventType.ItemEquipped, new EventContext { data = new ItemEquippedEventData(1, 9, EquipmentSlot.MainArm) });

        Assert.Equal(new[] { "equipped", "xp" }, trail);
    }
}
