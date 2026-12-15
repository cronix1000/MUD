namespace MudServer.Commands;

public static class CommandInitializer
{
    // Registers all built-in command handlers
    public static void RegisterAllCommands(CommandRegistry registry)
    {
        CombatCommandHandler.RegisterAll(registry);
        MovementCommandHandler.RegisterAll(registry);
        DigCommandHandler.RegisterAll(registry);
        ItemCommandHandler.RegisterAll(registry);
        SocialCommandHandler.RegisterAll(registry);
        LookCommandHandler.RegisterAll(registry);
        InteractCommandHandler.RegisterAll(registry);
        StatsCommandHandler.RegisterAll(registry);
        StopCommandHandler.RegisterAll(registry);
        AbilityCommandHandler.RegisterAll(registry);
        SkillsCommandHandler.RegisterAll(registry);
    }
}
