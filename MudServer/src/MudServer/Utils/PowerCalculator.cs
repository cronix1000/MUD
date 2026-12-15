namespace MudServer.Utils;

public static class PowerCalculator
{
    private const float STAT_BASE = 5.0f;
    private const float STRENGTH_WEIGHT = 2.0f;
    private const float DEXTERITY_WEIGHT = 0.5f;
    private const float INTELLIGENCE_WEIGHT = 2.0f;
    private const float WISDOM_WEIGHT = 0.5f;
    private const float MASTERY_BONUS_PER_LEVEL = 0.005f;
    private const float MASTERY_BONUS_CAP = 0.5f;
    private const float DEFAULT_ATTACK_INTERVAL = 1.0f;

    public static void RecalculateDerivedStats(Core.Registry registry, int entityID)
    {
        StatComponent? stats = registry.GetComponent<StatComponent>(entityID);
        if (stats is null) return;

        float statBase = STAT_BASE + STRENGTH_WEIGHT * stats.Strength + DEXTERITY_WEIGHT * stats.Dexterity;

        float weaponPower = 0.0f;
        int masteryLevel = 1;
        EquipmentComponent? equipment = registry.GetComponent<EquipmentComponent>(entityID);
        if (equipment is not null)
        {
            if (equipment.slots.TryGetValue(EquipmentSlot.MainArm, out int weaponId) && weaponId > 0)
            {
                WeaponComponent? weapon = registry.GetComponent<WeaponComponent>(weaponId);
                if (weapon is not null)
                {
                    weaponPower = (weapon.minDamage + weapon.maxDamage) / 2.0f;
                    weaponPower += stats.Strength * weapon.strScaling;
                    weaponPower += stats.Dexterity * weapon.dexScaling;
                    weaponPower += stats.Intelligence * weapon.intScaling;

                    ItemComponent? itemComp = registry.GetComponent<ItemComponent>(weaponId);
                    SkillHolderComponent? holder = registry.GetComponent<SkillHolderComponent>(entityID);
                    if (itemComp is not null && holder is not null && itemComp.primarySkillId != -1)
                    {
                        masteryLevel = holder.GetMastery(itemComp.primarySkillId);
                    }
                }
            }
        }

        MobAttackComponent? mobAttack = registry.GetComponent<MobAttackComponent>(entityID);
        if (mobAttack is not null)
        {
            weaponPower += mobAttack.attackDamage;
        }

        float masteryBonus = Math.Min(MASTERY_BONUS_CAP, MASTERY_BONUS_PER_LEVEL * (masteryLevel - 1));
        stats.Power = (int)((statBase + weaponPower) * (1.0f + masteryBonus) + 0.5f);
        stats.MagicPower = (int)(STAT_BASE + INTELLIGENCE_WEIGHT * stats.Intelligence +
            WISDOM_WEIGHT * stats.Wisdom + stats.MagicDamage + 0.5f);
    }

    public static float AttackInterval(Core.Registry registry, int entityID)
    {
        MobAttackComponent? mobAttack = registry.GetComponent<MobAttackComponent>(entityID);
        if (mobAttack is not null)
        {
            return Math.Max(0.25f, mobAttack.attackSpeed);
        }

        StatComponent? stats = registry.GetComponent<StatComponent>(entityID);
        EquipmentComponent? equipment = registry.GetComponent<EquipmentComponent>(entityID);

        float baseWindup = DEFAULT_ATTACK_INTERVAL;
        string scalingStat = "";
        float scalingFactor = 0.02f;
        if (equipment is not null && stats is not null)
        {
            if (equipment.slots.TryGetValue(EquipmentSlot.MainArm, out int weaponId) && weaponId > 0)
            {
                WeaponComponent? weapon = registry.GetComponent<WeaponComponent>(weaponId);
                if (weapon is not null)
                {
                    baseWindup = weapon.baseWindup;
                    scalingStat = weapon.scalingStat;
                    scalingFactor = weapon.scalingFactor;
                }
            }
        }

        int statValue = 0;
        if (stats is not null)
        {
            if (scalingStat == "strength") statValue = stats.Strength;
            else if (scalingStat == "dexterity") statValue = stats.Dexterity;
            else if (scalingStat == "intelligence") statValue = stats.Intelligence;
        }

        float reduction = 1.0f - (1.0f / (1.0f + statValue * scalingFactor));
        reduction = Math.Min(reduction, 0.8f);
        return Math.Max(0.2f, baseWindup * (1.0f - reduction));
    }
}
