using NLua;

namespace MudServer.Scripting;

public sealed class ScriptEventBridge
{
    private EventBus bus;
    private ScriptManager scripts;

    public ScriptEventBridge(EventBus b, ScriptManager s)
    {
        bus = b;
        scripts = s;

        // --- BRIDGE: ROOM ENTERED ---
        bus.Subscribe(EventType.RoomEntered, ctx =>
        {
            RoomEventData data = (RoomEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["entity_id"] = data.EntityID;
            luaTable["room_id"] = data.RoomID;

            scripts.dispatch_event("RoomEntered", luaTable);
        });

        bus.Subscribe(EventType.CombatHit, ctx =>
        {
            CombatEventData data = (CombatEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["attacker_id"] = data.attackerID;
            luaTable["victim_id"] = data.victimID;

            scripts.dispatch_event("CombatHit", luaTable);
        });

        bus.Subscribe(EventType.XpGain, ctx =>
        {
            XpGainEventData data = (XpGainEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["player_id"] = data.playerID;
            luaTable["amount"] = data.amount;
            luaTable["source"] = data.source;

            scripts.dispatch_event("XpGain", luaTable);
        });

        bus.Subscribe(EventType.LevelUp, ctx =>
        {
            LevelUpEventData data = (LevelUpEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["player_id"] = data.playerID;
            luaTable["new_level"] = data.newLevel;

            scripts.dispatch_event("LevelUp", luaTable);
        });

        bus.Subscribe(EventType.QuestAccept, ctx =>
        {
            QuestEventData data = (QuestEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["player_id"] = data.playerID;
            luaTable["quest_id"] = data.questId;

            scripts.dispatch_event("QuestAccept", luaTable);
        });

        bus.Subscribe(EventType.QuestObjectiveProgress, ctx =>
        {
            QuestEventData data = (QuestEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["player_id"] = data.playerID;
            luaTable["quest_id"] = data.questId;
            luaTable["objective_id"] = data.objectiveId;
            luaTable["count"] = data.count;

            scripts.dispatch_event("QuestObjectiveProgress", luaTable);
        });

        bus.Subscribe(EventType.QuestComplete, ctx =>
        {
            QuestEventData data = (QuestEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["player_id"] = data.playerID;
            luaTable["quest_id"] = data.questId;

            scripts.dispatch_event("QuestComplete", luaTable);
        });

        bus.Subscribe(EventType.FactionChange, ctx =>
        {
            FactionChangeEventData data = (FactionChangeEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["player_id"] = data.playerID;
            luaTable["faction_id"] = data.factionId;
            luaTable["old_standing"] = data.oldStanding;
            luaTable["new_standing"] = data.newStanding;

            scripts.dispatch_event("FactionChange", luaTable);
        });

        bus.Subscribe(EventType.SkillLevelUp, ctx =>
        {
            SkillLevelUpEventData data = (SkillLevelUpEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["player_id"] = data.playerID;
            luaTable["skill_key"] = data.skillKey;
            luaTable["new_level"] = data.newLevel;

            scripts.dispatch_event("SkillLevelUp", luaTable);
        });

        bus.Subscribe(EventType.EntityDeath, ctx =>
        {
            EntityDeathEventData data = (EntityDeathEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["killer_id"] = data.killerID;
            luaTable["victim_id"] = data.victimID;
            luaTable["skill_id"] = data.skillID;

            scripts.dispatch_event("EntityDeath", luaTable);
        });

        bus.Subscribe(EventType.ItemEquipped, ctx =>
        {
            ItemEquippedEventData data = (ItemEquippedEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["player_id"] = data.player;
            luaTable["item_id"] = data.itemId;

            scripts.dispatch_event("ItemEquipped", luaTable);
        });

        bus.Subscribe(EventType.ItemUnequipped, ctx =>
        {
            ItemUnequippedEventData data = (ItemUnequippedEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["player_id"] = data.player;
            luaTable["item_id"] = data.itemId;
            luaTable["slot"] = EquipmentSlotInfo.SlotToString(data.slot);

            scripts.dispatch_event("ItemUnequipped", luaTable);
        });

        bus.Subscribe(EventType.ItemDropped, ctx =>
        {
            ItemDroppedEventData data = (ItemDroppedEventData)ctx.data!;

            LuaTable luaTable = scripts.NewTable();
            luaTable["player_id"] = data.player;
            luaTable["item_id"] = data.itemId;
            luaTable["room_id"] = data.roomId;

            scripts.dispatch_event("ItemDropped", luaTable);
        });
    }
}
