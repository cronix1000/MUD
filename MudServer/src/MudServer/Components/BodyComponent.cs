namespace MudServer.Components;

public enum StatType
{
    Strength, Intelligence, Wisdom, Dexterity,
    MaxHealth, Armour, MagicDefense, AttackSpeed
}

public sealed class StatModifier
{
    public string source = "";
    public StatType target;
    public float value;
    public bool isPercent;
}

public enum MutationType { Replacement, Additive }

public enum BodyPartSlot
{
    Head,
    Eyes,
    Throat,
    Torso,
    Back,
    Arms,
    Legs,
    Tail,
    Heart,
    Lungs,
    Blood,
    Bone,
    Brain,
    Skin,
}

public sealed class BodyPart
{
    public string name = "";
    public MutationType type;
    public int energyCost = 0;
    public List<StatModifier> statBonuses = new();
}

public sealed class BodyComponent
{
    public SortedDictionary<BodyPartSlot, BodyPart> activeMutations = new();
}
