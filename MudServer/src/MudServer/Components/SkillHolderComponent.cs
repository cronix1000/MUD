namespace MudServer.Components;

public sealed class SkillProgress
{
    public int level = 1;
    public int xp = 0;
    public int uses = 0;
}

public static class SkillXPTable
{
    public static int XPForNextLevel(int level)
    {
        return (int)(100.0 * Math.Pow(level, 1.5));
    }
}

// The "Spellbook" attached to the Player Entity
public sealed class SkillHolderComponent
{
    // The Input Map: "User Text" -> "Actual Skill Entity"
    // This allows multiple aliases for the same skill!
    public SortedDictionary<string, int> skillAliases = new();

    public SortedDictionary<int, double> cooldowns = new();

    // The Progress Map: "Skill Entity" -> XP/Level/Uses
    public SortedDictionary<int, SkillProgress> skills = new();

    // Helper to find what the user meant
    public int Lookup(string input)
    {
        if (skillAliases.TryGetValue(input, out int skillID)) return skillID;
        return -1;
    }

    public bool IsReady(int skillID, double currentGlobalTime)
    {
        if (!cooldowns.TryGetValue(skillID, out double until)) return true;
        return currentGlobalTime >= until;
    }

    public void SetCooldown(int skillID, double currentGlobalTime, float duration)
    {
        cooldowns[skillID] = currentGlobalTime + duration;
    }

    public SkillProgress GetOrCreate(int skillID)
    {
        if (!skills.TryGetValue(skillID, out SkillProgress? progress))
        {
            progress = new SkillProgress();
            skills[skillID] = progress;
        }
        return progress;
    }

    public int GetMastery(int skillId)
    {
        if (skills.TryGetValue(skillId, out SkillProgress? progress))
        {
            return progress.level;
        }
        return 1;
    }

    public bool AddXP(int skillID, int amount)
    {
        SkillProgress progress = GetOrCreate(skillID);
        progress.uses++;
        progress.xp += amount;
        bool leveledUp = false;
        while (progress.xp >= SkillXPTable.XPForNextLevel(progress.level))
        {
            progress.xp -= SkillXPTable.XPForNextLevel(progress.level);
            progress.level++;
            leveledUp = true;
        }
        return leveledUp;
    }
}
