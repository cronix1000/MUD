using System.Text;
using System.Text.Json.Nodes;

namespace MudServer.Commands;

public static class StatsCommandHandler
{
    private static string PadRight(string s, int width)
    {
        if (s.Length >= width) return s;
        return s.PadRight(width);
    }

    public static void RegisterAll(CommandRegistry registry)
    {
        registry.RegisterWithAliases("stats", HandleStats, new List<string> { "score", "st" }, PermissionLevel.Player);
    }

    private static CommandResult HandleStats(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        EntityID playerID = client.playerEntityID;
        ClientComponent? clientComp = ctx.registry!.GetComponent<ClientComponent>(playerID);
        if (clientComp is null) return CommandResult.Failure("You have no body.");

        StatComponent? stats = ctx.registry.GetComponent<StatComponent>(playerID);
        NameComponent? nameComp = ctx.registry.GetComponent<NameComponent>(playerID);
        SkillHolderComponent? holder = ctx.registry.GetComponent<SkillHolderComponent>(playerID);

        string name = nameComp is not null ? nameComp.displayName : "You";
        StringBuilder sheet = new("&W" + name + "&X\r\n");

        JsonObject jsonData = new();

        LevelComponent? playerLevel = ctx.registry.GetComponent<LevelComponent>(playerID);
        if (playerLevel is not null)
        {
            int needed = PlayerXP.XpToNextLevel(playerLevel.Level);
            sheet.Append("&YLevel &w").Append(playerLevel.Level);
            if (playerLevel.Level < PlayerXP.MAX_LEVEL)
            {
                sheet.Append("   XP ").Append(playerLevel.Exp).Append('/').Append(needed);
            }
            sheet.Append("&X\r\n");

            jsonData["level"] = playerLevel.Level;
            jsonData["xp"] = playerLevel.Exp;
            jsonData["xp_next"] = needed;
        }

        if (stats is not null)
        {
            sheet.Append("&GHP &w").Append(stats.Health).Append('/').Append(stats.MaxHealth)
                 .Append("   &CMana &w").Append(stats.Mana).Append("&X\r\n");
            sheet.Append("&YPower &w").Append(stats.Power)
                 .Append("   &MMagic Power &w").Append(stats.MagicPower).Append("&X\r\n");
            sheet.Append("&wStr ").Append(stats.Strength)
                 .Append("  Dex ").Append(stats.Dexterity)
                 .Append("  Int ").Append(stats.Intelligence)
                 .Append("  Wis ").Append(stats.Wisdom).Append("\r\n");
            sheet.Append("&wArmour ").Append(stats.Armour)
                 .Append("  Magic Defence ").Append(stats.MagicDefense).Append("\r\n");

            jsonData["hp"] = stats.Health;
            jsonData["max_hp"] = stats.MaxHealth;
            jsonData["mana"] = stats.Mana;
            jsonData["power"] = stats.Power;
            jsonData["magic_power"] = stats.MagicPower;
        }

        if (holder is not null && holder.skills.Count > 0)
        {
            List<KeyValuePair<int, SkillProgress>> entries = new(holder.skills);
            entries.Sort((a, b) =>
            {
                if (a.Value.level != b.Value.level) return b.Value.level.CompareTo(a.Value.level);
                return b.Value.uses.CompareTo(a.Value.uses);
            });

            sheet.Append("&WSkills:&X\r\n");
            JsonObject skillsJson = new();
            foreach (KeyValuePair<int, SkillProgress> entry in entries)
            {
                SkillDefinitionComponent? skillDef = ctx.registry.GetComponent<SkillDefinitionComponent>(entry.Key);
                string skillName = skillDef is not null ? skillDef.name : "Unknown";
                SkillProgress progress = entry.Value;
                int needed = SkillXPTable.XPForNextLevel(progress.level);
                int filled = 0;
                if (needed > 0) filled = Math.Min(10, progress.xp * 10 / needed);
                string bar = new('#', filled);
                bar += new string('.', 10 - filled);

                sheet.Append("  &w").Append(PadRight(skillName, 18))
                     .Append(" lvl ").Append(progress.level)
                     .Append("  [").Append(bar).Append("] ").Append(progress.xp).Append('/')
                     .Append(needed).Append(" xp\r\n");

                skillsJson[skillName] = new JsonObject
                {
                    ["level"] = progress.level,
                    ["xp"] = progress.xp,
                    ["uses"] = progress.uses
                };
            }
            jsonData["skills"] = skillsJson;
        }
        else
        {
            sheet.Append("&WSkills: &wnone yet - go use one!&X\r\n");
        }

        GameMessage msg = new();
        msg.type = "stats";
        msg.consoleText = sheet.ToString();
        msg.jsonData = jsonData.ToJsonString();
        clientComp.QueueGameMessage(msg);
        return CommandResult.Success();
    }
}
