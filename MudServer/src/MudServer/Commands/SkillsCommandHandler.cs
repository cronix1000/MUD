namespace MudServer.Commands;

public static class SkillsCommandHandler
{
    public static void RegisterAll(CommandRegistry registry)
    {
        registry.Register("skills", HandleSkillsCall, PermissionLevel.Player);
    }

    private static string ToLower(string s)
    {
        return TextHelperFunctions.ToLower(s);
    }

    private static string ListCategorySkills(GameContext ctx, ClientConnection client,
        SkillHolderComponent? holder, SkillCategory cat)
    {
        string sheet = "&W" + cat.name + "&X";
        if (cat.description.Length > 0)
        {
            sheet += " - " + cat.description;
        }
        sheet += "\r\n";

        int listed = 0;
        foreach (EntityID e in ctx.registry!.view<SkillDefinitionComponent>())
        {
            SkillDefinitionComponent? def = ctx.registry.GetComponent<SkillDefinitionComponent>(e);
            if (def is null || def.category != cat.id) continue;
            ++listed;

            string line = "  &Y" + def.name + "&X";
            if (holder is not null)
            {
                if (holder.skills.TryGetValue(e, out SkillProgress? progress))
                {
                    line += " &wLv " + progress.level + "&X ("
                        + progress.xp + "/"
                        + SkillXPTable.XPForNextLevel(progress.level) + " xp, "
                        + progress.uses + " uses)";
                }
                else
                {
                    line += " &w(untrained)&X";
                }
            }
            if (def.description.Length > 0)
            {
                line += "\r\n      &w" + def.description + "&X";
            }
            sheet += line + "\r\n";
        }

        if (listed == 0)
        {
            sheet += "  &wNothing is taught on this path yet.&X\r\n";
        }
        return sheet;
    }

    private static CommandResult HandleSkillsCall(ClientConnection client, List<string> parameters, GameContext ctx)
    {
        EntityID playerID = client.playerEntityID;
        SkillHolderComponent? holder = ctx.registry!.GetComponent<SkillHolderComponent>(playerID);

        if (parameters.Count == 0)
        {
            string sheet = "&WYour paths:&X\r\n";
            foreach (KeyValuePair<string, SkillCategory> pair in ctx.factories!.skills.categories)
            {
                int count = 0;
                foreach (EntityID e in ctx.registry.view<SkillDefinitionComponent>())
                {
                    SkillDefinitionComponent? def = ctx.registry.GetComponent<SkillDefinitionComponent>(e);
                    if (def is not null && def.category == pair.Key) ++count;
                }
                sheet += "  &Y" + pair.Value.name + "&X (&w" + pair.Key + "&X) - "
                    + count + " skill(s)\r\n";
            }
            sheet += "  &MCasting&X (&wcasting&X) - the trees of magic\r\n";
            sheet += "Type '&wskills <path>&X' for details.\r\n";
            return CommandResult.Success(sheet);
        }

        string topic = ToLower(parameters[0]);

        if (topic == "casting" || topic == "magic" || topic == "grimoire")
        {
            if (ctx.scripts is not null && ctx.scripts.ShowGrimoire(playerID))
            {
                return CommandResult.Success();
            }
            return CommandResult.Failure("The trees are silent.");
        }

        if (!ctx.factories!.skills.categories.TryGetValue(topic, out SkillCategory? cat))
        {
            return CommandResult.Failure("There is no path called '" + topic + "'. Type '&wskills&X' to list them.");
        }

        return CommandResult.Success(ListCategorySkills(ctx, client, holder, cat));
    }
}
