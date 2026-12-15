namespace MudServer.Components;

public sealed class CombatIntentComponent
{
    public int targetID;               // Who we're attacking/affecting
    public int skillID;                // Which skill was used
    public string actionType = "";     // "attack", "heal", "buff", "debuff", etc.
    public float magnitude;            // Damage amount, heal amount, etc.
    public string damageType = "";     // "physical", "fire", "ice", "heal", etc.
    public string dataString = "";     // Extra data like "critical_hit", "poison", etc.
    public List<string> addedTags = new(); // Additional effect tags
    public int sourceID;               // Who initiated this combat action
    public bool attackOnce = false;
    public double nextFireTime = 0.0;   // Renewal timestamp for auto-attack intents; 0 = due now

    // One-shot skill results waiting to fire while a renewing auto-attack
    // intent occupies this component slot.
    public List<CombatIntentComponent> queuedOneShots = new();

    public CombatIntentComponent Clone()
    {
        CombatIntentComponent copy = new()
        {
            targetID = targetID,
            skillID = skillID,
            actionType = actionType,
            magnitude = magnitude,
            damageType = damageType,
            dataString = dataString,
            addedTags = new List<string>(addedTags),
            sourceID = sourceID,
            attackOnce = attackOnce,
            nextFireTime = nextFireTime
        };
        foreach (CombatIntentComponent oneShot in queuedOneShots)
        {
            copy.queuedOneShots.Add(oneShot.Clone());
        }
        return copy;
    }
}
