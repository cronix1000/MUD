namespace MudServer.Core;

public sealed class GameContext
{
    public Registry? registry;
    public EventBus? eventBus;
    public World.WorldManager? worldManager;
    public Scripting.ScriptManager? scripts;
    public Database.IDatabase? db;
    public TimeData? time;
    public Factories.FactoryManager? factories;
    public Utils.EntityResolver? entityFind;
    public Commands.CommandRegistry? commandRegistry;
    public Systems.CombatSystem? combatSystem;
    public int worldVersion;
    public string worldNote = "";
}
