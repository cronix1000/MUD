namespace MudServer.Components;

public sealed class BaseStatComponent
{
    public int Health = 0;
    public int MaxHealth = 0;
    public int Armour = 0;
    public int MagicDefense = 0;
    public int Mana = 0;
    public int MaxMana = 0;

    public int Strength = 0;
    public int Intelligence = 0;
    public int Dexterity = 0;

    public int AttackDamage = 0;
    public int MagicDamage = 0;

    public string damageType = "blunt";
}
