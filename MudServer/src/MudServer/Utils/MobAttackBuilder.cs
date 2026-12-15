namespace MudServer.Utils;

public sealed class MobAttackRoll
{
    public bool valid = false;
    public float multiplier = 1.0f;
    public string verb = "hits";
    public string damageType = "physical";
}

public static class MobAttackBuilder
{
    private static readonly Random rng = new();

    public static MobAttackRoll BuildAttack(Registry registry, int mobID, int targetID)
    {
        MobAttackRoll roll = new();
        MobAttackComponent? mobAttack = registry.GetComponent<MobAttackComponent>(mobID);
        if (mobAttack is null) return roll;

        if (mobAttack.hasLuaHook && mobAttack.luaAttackFunc is not null)
        {
            try
            {
                object[] result = mobAttack.luaAttackFunc.Call(mobID, targetID);
                if (result.Length > 0 && result[0] is NLua.LuaTable attackData)
                {
                    roll.valid = true;
                    roll.verb = TableGet(attackData, "verb", "hits");
                    float defaultMultiplier = 1.0f;
                    float multiplier = TableGet(attackData, "multiplier", defaultMultiplier);
                    if (multiplier == defaultMultiplier)
                    {
                        multiplier = TableGet(attackData, "damage", defaultMultiplier);
                    }
                    roll.multiplier = multiplier;
                    roll.damageType = TableGet(attackData, "damage_type", "physical");
                }
            }
            catch
            {
            }
            return roll;
        }

        if (mobAttack.attackPatterns.Count > 0)
        {
            MobAttackPattern pattern = mobAttack.attackPatterns[rng.Next(mobAttack.attackPatterns.Count)];
            roll.valid = true;
            roll.multiplier = pattern.multiplier;
            roll.verb = pattern.verb;
            roll.damageType = pattern.damageType;
        }

        return roll;
    }

    private static T TableGet<T>(NLua.LuaTable tbl, string key, T def)
    {
        object? v = tbl[key];
        if (v is null) return def;
        try
        {
            if (v is T typed) return typed;
            return (T)Convert.ChangeType(v, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
        }
        catch
        {
            return def;
        }
    }
}
