using NLua;

namespace MudServer.Components;

public sealed class MobAttackPattern
{
    public string verb = "";
    public float multiplier;
    public string damageType = "";
}

public sealed class MobAttackComponent
{
    public int attackDamage = 5;
    public float attackSpeed = 2.0f;
    public float criticalChance = 0.05f;
    public float criticalMultiplier = 1.5f;
    public List<MobAttackPattern> attackPatterns = new();

    public LuaFunction? luaAttackFunc;
    public bool hasLuaHook = false;
}
