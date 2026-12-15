namespace MudServer.Scripting;

// sol2 exposes only these members on the stats usertype, with these exact
// Lua-visible names; scripts write through them (state.lua mutates Mana/hp),
// so the adapter forwards to the live component.
public sealed class LuaStats
{
    private readonly StatComponent inner;

    public LuaStats(StatComponent s)
    {
        inner = s;
    }

    public int hp
    {
        get => inner.Health;
        set => inner.Health = value;
    }

    public int strength
    {
        get => inner.Strength;
        set => inner.Strength = value;
    }

    public int armour
    {
        get => inner.Armour;
        set => inner.Armour = value;
    }

    public int Mana
    {
        get => inner.Mana;
        set => inner.Mana = value;
    }
}

public struct InteractableContext
{
    public int interactableID;
    public int userID; // The entity using the interactable
    public int roomID;
    public int x, y; // Position where interaction occurs
    public string action; // "use", "activate", "open", "close", etc.
    public string parameters; // Optional parameters
}

public sealed class InteractableResult
{
    public bool success = false;
    public string actionType = "none"; // "teleport", "spawn_item", "send_message", "trigger_event", etc.
    public string message = ""; // Message to send to user
    public string roomMessage = ""; // Message to send to room

    // Teleport data
    public int targetRoomID = -1;
    public int targetX = -1;
    public int targetY = -1;

    // Item spawning
    public string spawnItemID = "";
    public int spawnX = -1;
    public int spawnY = -1;

    // Event triggering
    public string eventName = "";
    public List<string> eventParams = new();

    // State changes
    public string newState = ""; // For doors, switches, etc.
    public bool consumeOnUse = false;
}

public struct SkillContext
{
    public int sourceID;       // The Player
    public int targetID;       // The Victim / Anvil / Tree
    public int skillID;        // The specific skill being used (allows JSON lookups)

    public int masteryLevel;   // The player's skill level (1-100)
    public int basePower;      // Context dependent: Weapon Dmg, Tool Tier, or Station Level
}

public sealed class SkillResult
{
    public bool success;
    public int skillID;            // Which skill was used (added for combat intent)
    public string actionType = ""; // "attack", "craft", "gather"
    public float magnitude;        // Damage Mult / Craft Quality / Gather Amount
    public string damageType = ""; // "fire", "physical" (or product ID for crafting)
    public string dataString = ""; // Extra data (e.g. "critical_hit")
    public List<string> addedTags = new();
}

public struct ItemScriptContext
{
    public int userID = -1;
    public int itemID = -1;
    public int slot; // sol2 marshals the C++ EquipmentSlot enum as a number; int keeps that behaviour
    public string itemTemplateID = "";
    public int roomID = -1;
    public int x = 0;
    public int y = 0;

    public ItemScriptContext()
    {
    }
}

public sealed class ItemScriptResult
{
    public bool success = false;
    public bool cancelEquip = false;
    public bool cancelUnequip = false;
    public bool cancelDrop = false;
    public string message = "";
    public string roomMessage = "";
}
