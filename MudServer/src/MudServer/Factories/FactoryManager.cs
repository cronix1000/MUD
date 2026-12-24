namespace MudServer.Factories;

public sealed class FactoryManager
{
    public GameContext ctx;

    public ItemFactory items;
    public MobFactory mobs;
    public LootFactory loot;
    public DialogueFactory dialogue;
    public PlayerFactory player;
    public SkillFactory skills;
    public InteractableFactory interactables;
    public RecipeFactory recipes;
    public FactionFactory factions;
    public ShopFactory shops;

    public FactoryManager(GameContext g)
    {
        ctx = g;
        items = new ItemFactory(g);
        mobs = new MobFactory(g);
        loot = new LootFactory();
        dialogue = new DialogueFactory(g);
        player = new PlayerFactory(g);
        skills = new SkillFactory(g);
        interactables = new InteractableFactory(g);
        recipes = new RecipeFactory(g);
        factions = new FactionFactory(g);
        shops = new ShopFactory(g);
    }

    // One function to load the entire game database.
    // Source of truth: the world.* / players.* tables in MUD_DATABASE_URL.
    public void LoadAllData()
    {
        Console.Out.WriteLine("Loading Game Database from Postgres...");

        const string worldId = "default";

        if (ctx.db is null)
        {
            Console.Error.WriteLine("[FactoryManager] No database available; aborting LoadAllData.");
            return;
        }

        ctx.db.LoadTerrain();

        items.LoadItemTemplatesFromJson(ctx.db.LoadItems(worldId));
        mobs.LoadMobTemplatesFromJson(ctx.db.LoadMobs(worldId));
        interactables.LoadInteractableTemplatesFromJson(ctx.db.LoadInteractables(worldId));
        skills.LoadSkillsFromJson(ctx.db.LoadSkills(worldId));
        loot.LoadLootTablesFromJson(ctx.db.LoadLootTables(worldId));
        dialogue.LoadDialogueAndVoicesFromJson(ctx.db.LoadDialogues(worldId));
        recipes.LoadRecipesFromJson(ctx.db.LoadRecipes(worldId));
        factions.LoadFactionsFromJson(ctx.db.LoadFactions(worldId));
        shops.LoadShopsFromJson(ctx.db.LoadShopKeepers(worldId));

        if (ctx.db.LoadWorldVersion() is (int version, string note))
        {
            ctx.worldVersion = version;
            ctx.worldNote = note;
            Console.Out.WriteLine(note.Length > 0
                ? $"[FactoryManager] World content version: {version} ({note})."
                : $"[FactoryManager] World content version: {version}.");
        }

        Console.Out.WriteLine("Database Loaded Successfully.");
    }

    public bool TemplateExists(string id)
    {
        if (items.itemTemplates.ContainsKey(id)) return true;
        if (mobs.mobTemplates.ContainsKey(id)) return true;
        if (loot.lootTables.ContainsKey(id)) return true;
        return false;
    }
}
