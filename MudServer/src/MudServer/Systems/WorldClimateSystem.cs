namespace MudServer.Systems;

// WorldClimateSystem - Manages weather and time per zone/floor
//
// PERFORMANCE OPTIMIZATIONS:
// - Updates at configurable interval (default 1 sec), not every tick
// - Only processes zones with active players
// - Caches zone lookups by zoneId string
// - Throttles updates for empty zones
// - Batches effect calculations
public sealed class WorldClimateSystem
{
    private readonly GameContext ctx;

    // Performance settings
    private float updateInterval = 1.0f;     // Update climate every 1 second (not every tick)
    private float timeAccumulator = 0.0f;    // Time since last update
    private float timeScale = 60.0f;         // Game time multiplier (1 real sec = 60 game sec = 1 game min)

    // Zone cache for fast lookups
    private readonly Dictionary<string, EntityID> zoneEntityCache = new();  // zoneId -> entityId

    // Throttling for empty zones (seconds between updates when no players)
    private const float EMPTY_ZONE_UPDATE_INTERVAL = 10.0f;

    // Simple random number generation
    private static readonly Random rng = new();

    public WorldClimateSystem(GameContext ctx)
    {
        this.ctx = ctx;
    }

    public void Update(float deltaTime)
    {
        timeAccumulator += deltaTime;

        // Only update climate at configured interval (default 1 second)
        // This is a MAJOR performance optimization - not running every tick
        if (timeAccumulator < updateInterval)
        {
            return;
        }

        timeAccumulator -= updateInterval;

        // Process all climate zones
        foreach (EntityID entity in ctx.registry!.view<ZoneClimateComponent>())
        {
            ZoneClimateComponent? climate = ctx.registry.GetComponent<ZoneClimateComponent>(entity);
            if (climate is null) continue;

            // PERFORMANCE: Throttle empty zones
            // If no players in zone, only update every 10 seconds instead of every second
            if (!climate.hasActivePlayers)
            {
                climate.timeSinceLastUpdate += updateInterval;
                if (climate.timeSinceLastUpdate < EMPTY_ZONE_UPDATE_INTERVAL)
                {
                    continue;  // Skip this update
                }
                climate.timeSinceLastUpdate = 0.0f;
            }

            // Update game time
            UpdateTime(climate, updateInterval);

            // Update weather (only for outdoor zones)
            if (climate.isOutdoor)
            {
                UpdateWeather(climate);
            }

            // Apply environmental effects to entities in this zone
            if (climate.hasActivePlayers)
            {
                ApplyEffectsToEntitiesInZone(climate.zoneId, climate);
            }
        }
    }

    private void UpdateTime(ZoneClimateComponent climate, float deltaTime)
    {
        // Convert real time to game time
        // timeScale: 1 real second = X game seconds
        // Default: 60 = 1 real second = 1 game minute
        float gameSecondsElapsed = deltaTime * timeScale;
        climate.timeAccumulator += gameSecondsElapsed;

        // Check if we've accumulated a full game minute
        while (climate.timeAccumulator >= 60.0f)
        {
            climate.timeAccumulator -= 60.0f;

            // Store old phase for change detection
            TimePhase oldPhase = climate.currentPhase;

            // Increment game hour
            climate.gameHour++;

            // Check for day rollover
            if (climate.gameHour >= 24)
            {
                climate.gameHour = 0;
                climate.gameDay++;

                // Check for season/month rollover
                if (climate.gameDay > 30)
                {
                    climate.gameDay = 1;
                    climate.gameMonth++;

                    if (climate.gameMonth >= 4)
                    {
                        climate.gameMonth = 0;
                        climate.gameYear++;
                    }

                    AdvanceSeason(climate);
                }
            }

            // Update cached time phase
            climate.currentPhase = ClimateUtils.HourToPhase(climate.gameHour);

            // Broadcast phase change if different
            if (climate.currentPhase != oldPhase)
            {
                BroadcastTimePhaseChange(climate.zoneId, oldPhase, climate.currentPhase);
            }

            // Fire Lua event for hour change
            ctx.scripts!.execute_hook("on_hour_changed", climate.zoneId, climate.gameHour);
        }
    }

    private void UpdateWeather(ZoneClimateComponent climate)
    {
        // Calculate weather change chance based on climate type and season
        float changeChance = CalculateWeatherChangeChance(climate.climateType,
                                                           (Season)climate.gameMonth);

        // Roll for weather change
        if (RandomFloat() > changeChance)
        {
            return;  // No change this hour
        }

        // Determine next weather state
        WeatherCondition newWeather = DetermineNextWeather(climate);

        if (newWeather != climate.currentWeather)
        {
            WeatherCondition oldWeather = climate.currentWeather;

            // Start transition
            climate.targetWeather = newWeather;
            climate.weatherTransition = 0.0f;

            // For now, instant change (can be smoothed later)
            climate.currentWeather = newWeather;
            climate.targetWeather = newWeather;

            // Update derived properties
            climate.temperature = CalculateTemperature(climate);
            climate.visibility = CalculateVisibility(climate);

            // Broadcast change
            BroadcastWeatherChange(climate.zoneId, oldWeather, newWeather);

            // Fire Lua event
            ctx.scripts!.execute_hook("on_weather_changed", climate.zoneId,
                                       (int)oldWeather,
                                       (int)newWeather);
        }
    }

    private WeatherCondition DetermineNextWeather(ZoneClimateComponent climate)
    {
        // Simple Markov chain for weather transitions
        // Each weather state has probabilities for what it can transition to

        WeatherCondition current = climate.currentWeather;
        float roll = RandomFloat();

        // Define transition probabilities
        // Format: {weather1, prob1, weather2, prob2, ...}
        // Probabilities should sum to 1.0
        switch (current)
        {
            case WeatherCondition.CLEAR:
                if (roll < 0.70f) return WeatherCondition.CLEAR;
                if (roll < 0.90f) return WeatherCondition.PARTLY_CLOUDY;
                return WeatherCondition.CLOUDY;

            case WeatherCondition.PARTLY_CLOUDY:
                if (roll < 0.40f) return WeatherCondition.CLEAR;
                if (roll < 0.70f) return WeatherCondition.PARTLY_CLOUDY;
                if (roll < 0.90f) return WeatherCondition.CLOUDY;
                return WeatherCondition.OVERCAST;

            case WeatherCondition.CLOUDY:
                if (roll < 0.30f) return WeatherCondition.PARTLY_CLOUDY;
                if (roll < 0.60f) return WeatherCondition.CLOUDY;
                if (roll < 0.80f) return WeatherCondition.OVERCAST;
                return WeatherCondition.LIGHT_RAIN;

            case WeatherCondition.OVERCAST:
                if (roll < 0.30f) return WeatherCondition.CLOUDY;
                if (roll < 0.50f) return WeatherCondition.OVERCAST;
                if (roll < 0.80f) return WeatherCondition.LIGHT_RAIN;
                return WeatherCondition.HEAVY_RAIN;

            case WeatherCondition.LIGHT_RAIN:
                if (roll < 0.20f) return WeatherCondition.CLOUDY;
                if (roll < 0.40f) return WeatherCondition.OVERCAST;
                if (roll < 0.70f) return WeatherCondition.LIGHT_RAIN;
                if (roll < 0.90f) return WeatherCondition.HEAVY_RAIN;
                return WeatherCondition.STORM;

            case WeatherCondition.HEAVY_RAIN:
                if (roll < 0.20f) return WeatherCondition.LIGHT_RAIN;
                if (roll < 0.50f) return WeatherCondition.HEAVY_RAIN;
                if (roll < 0.80f) return WeatherCondition.STORM;
                return WeatherCondition.LIGHT_RAIN;  // Storms break

            case WeatherCondition.STORM:
                if (roll < 0.40f) return WeatherCondition.STORM;  // Storms persist
                if (roll < 0.70f) return WeatherCondition.HEAVY_RAIN;
                return WeatherCondition.LIGHT_RAIN;

            case WeatherCondition.FOG:
                if (roll < 0.60f) return WeatherCondition.CLEAR;
                return WeatherCondition.FOG;

            case WeatherCondition.SNOW:
                if (roll < 0.30f) return WeatherCondition.CLEAR;
                if (roll < 0.70f) return WeatherCondition.SNOW;
                return WeatherCondition.LIGHT_RAIN;  // Snow melts

            default:
                return WeatherCondition.CLEAR;
        }
    }

    private static float CalculateWeatherChangeChance(ZoneClimateComponent.ClimateType type, Season season)
    {
        float baseChance = 0.15f;  // 15% base chance per check

        // Climate type modifiers
        switch (type)
        {
            case ZoneClimateComponent.ClimateType.TEMPERATE:
                break;  // Base chance
            case ZoneClimateComponent.ClimateType.TROPICAL:
                baseChance += 0.10f;  // More changeable
                break;
            case ZoneClimateComponent.ClimateType.ARID:
                baseChance -= 0.10f;  // More stable
                break;
            case ZoneClimateComponent.ClimateType.ARCTIC:
                baseChance -= 0.05f;
                break;
            default:
                break;
        }

        // Season modifiers
        switch (season)
        {
            case Season.SPRING:
                baseChance += 0.10f;  // Unpredictable spring weather
                break;
            case Season.SUMMER:
                baseChance -= 0.05f;  // More stable
                break;
            case Season.AUTUMN:
                baseChance += 0.15f;  // Very changeable
                break;
            case Season.WINTER:
                baseChance -= 0.05f;
                break;
        }

        return Math.Max(0.05f, Math.Min(0.50f, baseChance));  // Clamp 5-50%
    }

    private sbyte CalculateTemperature(ZoneClimateComponent climate)
    {
        // Base temperature from season and time
        int @base = ClimateUtils.CalculateBaseTemperature(
            (Season)climate.gameMonth,
            climate.currentPhase);

        // Weather modifiers
        switch (climate.currentWeather)
        {
            case WeatherCondition.CLEAR:
                @base += 5;
                break;
            case WeatherCondition.PARTLY_CLOUDY:
                // No change
                break;
            case WeatherCondition.CLOUDY:
                @base -= 3;
                break;
            case WeatherCondition.OVERCAST:
                @base -= 5;
                break;
            case WeatherCondition.LIGHT_RAIN:
                @base -= 8;
                break;
            case WeatherCondition.HEAVY_RAIN:
                @base -= 12;
                break;
            case WeatherCondition.STORM:
                @base -= 15;
                break;
            case WeatherCondition.FOG:
                @base -= 5;
                break;
            case WeatherCondition.SNOW:
                @base -= 20;
                break;
            default:
                break;
        }

        // Add some randomness (-2 to +2 degrees)
        @base += RandomInt(-2, 2);

        return (sbyte)@base;
    }

    private static byte CalculateVisibility(ZoneClimateComponent climate)
    {
        switch (climate.currentWeather)
        {
            case WeatherCondition.CLEAR:
            case WeatherCondition.PARTLY_CLOUDY:
                return 255;  // Unlimited
            case WeatherCondition.CLOUDY:
            case WeatherCondition.OVERCAST:
                return 200;  // ~200 feet
            case WeatherCondition.LIGHT_RAIN:
                return 150;
            case WeatherCondition.HEAVY_RAIN:
                return 80;
            case WeatherCondition.STORM:
                return 40;
            case WeatherCondition.FOG:
                return 30;
            case WeatherCondition.SNOW:
                return 60;
            default:
                return 255;
        }
    }

    public EntityID CreateClimateZone(string zoneId, string zoneName,
                                      ZoneClimateComponent.ClimateType type = ZoneClimateComponent.ClimateType.TEMPERATE,
                                      bool isOutdoor = true)
    {
        EntityID entity = ctx.registry!.CreateEntity();

        ZoneClimateComponent climate = new()
        {
            zoneId = zoneId,
            zoneName = zoneName,
            climateType = type,
            isOutdoor = isOutdoor
        };

        // Random initial weather based on climate
        climate.currentWeather = WeatherCondition.CLEAR;
        climate.temperature = CalculateTemperature(climate);
        climate.visibility = CalculateVisibility(climate);

        ctx.registry.AddComponent(entity, climate);

        // Cache the mapping
        zoneEntityCache[zoneId] = entity;

        return entity;
    }

    public ZoneClimateComponent? GetZoneClimate(string zoneId)
    {
        if (zoneEntityCache.TryGetValue(zoneId, out EntityID cached))
        {
            return ctx.registry!.GetComponent<ZoneClimateComponent>(cached);
        }

        // Fallback: search all zones (for zones created before cache)
        foreach (EntityID entity in ctx.registry!.view<ZoneClimateComponent>())
        {
            ZoneClimateComponent? climate = ctx.registry.GetComponent<ZoneClimateComponent>(entity);
            if (climate is not null && climate.zoneId == zoneId)
            {
                zoneEntityCache[zoneId] = entity;  // Cache for next time
                return climate;
            }
        }

        return null;
    }

    public ZoneClimateComponent? GetZoneClimate(EntityID entityId)
    {
        return ctx.registry!.GetComponent<ZoneClimateComponent>(entityId);
    }

    public void OnPlayerEnteredZone(string zoneId)
    {
        ZoneClimateComponent? climate = GetZoneClimate(zoneId);
        if (climate is not null)
        {
            climate.playerCount++;
            climate.hasActivePlayers = true;
            climate.timeSinceLastUpdate = 0.0f;  // Reset throttle

            // Apply immediate environmental effects
            ApplyEffectsToEntitiesInZone(zoneId, climate);
        }
    }

    public void OnPlayerExitedZone(string zoneId)
    {
        ZoneClimateComponent? climate = GetZoneClimate(zoneId);
        if (climate is not null)
        {
            if (climate.playerCount > 0)
            {
                climate.playerCount--;
            }
            if (climate.playerCount == 0)
            {
                climate.hasActivePlayers = false;
            }
        }
    }

    private void ApplyEffectsToEntitiesInZone(string zoneId, ZoneClimateComponent climate)
    {
        // Find all entities in this zone
        foreach (EntityID entity in ctx.registry!.view<PositionComponent>())
        {
            RegionComponent? region = ctx.registry.GetComponent<RegionComponent>(entity);

            if (region is null) continue;

            // Check if entity is in this zone
            if (region.region != zoneId) continue;

            // Apply effects
            ApplyEnvironmentalEffects(entity, zoneId);
        }
    }

    public void ApplyEnvironmentalEffects(int entityId, string zoneId)
    {
        ZoneClimateComponent? climate = GetZoneClimate(zoneId);
        if (climate is null) return;

        // Get or create environmental effects component
        EnvironmentalEffectComponent? effects = ctx.registry!.GetComponent<EnvironmentalEffectComponent>(entityId);
        if (effects is null)
        {
            ctx.registry.AddComponent(entityId, new EnvironmentalEffectComponent());
            effects = ctx.registry.GetComponent<EnvironmentalEffectComponent>(entityId);
        }

        // Clear old effects
        effects!.Clear();

        // Apply time-based effects
        switch (climate.currentPhase)
        {
            case TimePhase.NIGHT:
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.STEALTH_BONUS, magnitude = 20, duration = -1.0f, source = "night" });
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.ACCURACY_PENALTY, magnitude = -5, duration = -1.0f, source = "night" });
                break;
            case TimePhase.DAWN:
            case TimePhase.DUSK:
                // Transitional - minor effects
                break;
            default:
                break;
        }

        // Apply weather-based effects
        switch (climate.currentWeather)
        {
            case WeatherCondition.HEAVY_RAIN:
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.FIRE_PENALTY, magnitude = -25, duration = -1.0f, source = "rain" });
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.MOVEMENT_PENALTY, magnitude = -15, duration = -1.0f, source = "rain" });
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.ACCURACY_PENALTY, magnitude = -10, duration = -1.0f, source = "rain" });
                break;
            case WeatherCondition.STORM:
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.FIRE_PENALTY, magnitude = -40, duration = -1.0f, source = "storm" });
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.MOVEMENT_PENALTY, magnitude = -20, duration = -1.0f, source = "storm" });
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.ACCURACY_PENALTY, magnitude = -15, duration = -1.0f, source = "storm" });
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.STEALTH_PENALTY, magnitude = -20, duration = -1.0f, source = "storm" });
                break;
            case WeatherCondition.FOG:
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.STEALTH_BONUS, magnitude = 30, duration = -1.0f, source = "fog" });
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.ACCURACY_PENALTY, magnitude = -20, duration = -1.0f, source = "fog" });
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.MOVEMENT_PENALTY, magnitude = -20, duration = -1.0f, source = "fog" });
                break;
            case WeatherCondition.SNOW:
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.MOVEMENT_PENALTY, magnitude = -25, duration = -1.0f, source = "snow" });
                effects.AddEffect(new ClimateEffect { type = ClimateEffect.Type.ACCURACY_PENALTY, magnitude = -10, duration = -1.0f, source = "snow" });
                break;
            default:
                break;
        }
    }

    public string GetTimeString(string zoneId)
    {
        ZoneClimateComponent? climate = GetZoneClimate(zoneId);
        if (climate is null) return "Unknown time";

        string hourStr;
        if (climate.gameHour == 0) hourStr = "midnight";
        else if (climate.gameHour == 12) hourStr = "noon";
        else if (climate.gameHour < 12) hourStr = climate.gameHour + " AM";
        else hourStr = (climate.gameHour - 12) + " PM";

        return "It is " + hourStr + " on day " + climate.gameDay +
               " of " + ClimateUtils.SeasonToString((Season)climate.gameMonth) +
               ", year " + climate.gameYear;
    }

    public string GetWeatherString(string zoneId)
    {
        ZoneClimateComponent? climate = GetZoneClimate(zoneId);
        if (climate is null) return "Unknown weather";

        string result = "The weather is " +
                        ClimateUtils.WeatherToString(climate.currentWeather) + ".\n";
        result += "Temperature: " + climate.temperature + "F\n";
        result += "Wind: " + climate.windSpeed + " mph from the " +
                  (int)climate.windDir + "\n";

        if (climate.visibility < 255)
        {
            result += "Visibility: " + climate.visibility + " feet\n";
        }

        return result;
    }

    public void SetWeather(string zoneId, WeatherCondition weather)
    {
        ZoneClimateComponent? climate = GetZoneClimate(zoneId);
        if (climate is null) return;

        WeatherCondition oldWeather = climate.currentWeather;
        climate.currentWeather = weather;
        climate.temperature = CalculateTemperature(climate);
        climate.visibility = CalculateVisibility(climate);

        BroadcastWeatherChange(zoneId, oldWeather, weather);
    }

    public void SetTime(string zoneId, byte hour, byte day, byte month)
    {
        ZoneClimateComponent? climate = GetZoneClimate(zoneId);
        if (climate is null) return;

        TimePhase oldPhase = climate.currentPhase;

        climate.gameHour = (byte)(hour % 24);
        climate.gameDay = (byte)Math.Max(1, Math.Min(30, (int)day));
        climate.gameMonth = (byte)(month % 4);
        climate.currentPhase = ClimateUtils.HourToPhase(climate.gameHour);

        if (climate.currentPhase != oldPhase)
        {
            BroadcastTimePhaseChange(zoneId, oldPhase, climate.currentPhase);
        }
    }

    public void ForceWeatherChange(string zoneId)
    {
        ZoneClimateComponent? climate = GetZoneClimate(zoneId);
        if (climate is null) return;

        WeatherCondition newWeather = DetermineNextWeather(climate);
        if (newWeather != climate.currentWeather)
        {
            SetWeather(zoneId, newWeather);
        }
    }

    public void SetUpdateInterval(float seconds)
    {
        updateInterval = seconds;
    }

    public void SetTimeScale(float scale)
    {
        timeScale = scale;
    }

    public List<string> GetActiveZones()
    {
        List<string> activeZones = new();

        foreach (EntityID entity in ctx.registry!.view<ZoneClimateComponent>())
        {
            ZoneClimateComponent? climate = ctx.registry.GetComponent<ZoneClimateComponent>(entity);
            if (climate is not null && climate.hasActivePlayers)
            {
                activeZones.Add(climate.zoneId);
            }
        }

        return activeZones;
    }

    private void AdvanceSeason(ZoneClimateComponent climate)
    {
        // Season just changed - could trigger events
        Season newSeason = (Season)climate.gameMonth;

        ctx.scripts!.execute_hook("on_season_changed", climate.zoneId,
                                   (int)newSeason);
    }

    private void BroadcastWeatherChange(string zoneId, WeatherCondition oldWeather, WeatherCondition newWeather)
    {
        string msg = GenerateWeatherTransitionMessage(oldWeather, newWeather);
        if (msg.Length == 0) return;

        foreach (EntityID entity in ctx.registry!.view<ClientComponent>())
        {
            ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(entity);
            RegionComponent? region = ctx.registry.GetComponent<RegionComponent>(entity);

            if (client is not null && client.client is not null && region is not null && region.region == zoneId)
            {
                client.client.QueueMessage(msg);
            }
        }
    }

    private void BroadcastTimePhaseChange(string zoneId, TimePhase oldPhase, TimePhase newPhase)
    {
        string msg = GenerateTimePhaseMessage(newPhase);
        if (msg.Length == 0) return;

        foreach (EntityID entity in ctx.registry!.view<ClientComponent>())
        {
            ClientComponent? client = ctx.registry.GetComponent<ClientComponent>(entity);
            RegionComponent? region = ctx.registry.GetComponent<RegionComponent>(entity);

            if (client is not null && client.client is not null && region is not null && region.region == zoneId)
            {
                client.client.QueueMessage(msg);
            }
        }
    }

    private static string GenerateWeatherTransitionMessage(WeatherCondition from, WeatherCondition to)
    {
        if (from == to) return "";

        switch (to)
        {
            case WeatherCondition.CLEAR:
                return "The clouds part and sunlight breaks through.";
            case WeatherCondition.PARTLY_CLOUDY:
                return "A few clouds drift across the sky.";
            case WeatherCondition.CLOUDY:
                return "Clouds begin to gather overhead.";
            case WeatherCondition.OVERCAST:
                return "The sky darkens as heavy clouds obscure the sun.";
            case WeatherCondition.LIGHT_RAIN:
                return "A light rain begins to fall.";
            case WeatherCondition.HEAVY_RAIN:
                return "The rain intensifies, coming down in sheets.";
            case WeatherCondition.STORM:
                return "Thunder rumbles as a storm rolls in!";
            case WeatherCondition.FOG:
                return "A thick fog begins to settle in.";
            case WeatherCondition.SNOW:
                return "Snowflakes begin to drift down from the sky.";
            default:
                return "";
        }
    }

    private static string GenerateTimePhaseMessage(TimePhase phase)
    {
        switch (phase)
        {
            case TimePhase.DAWN:
                return "The first light of dawn breaks across the horizon.";
            case TimePhase.MORNING:
                return "Morning has arrived.";
            case TimePhase.AFTERNOON:
                return "The sun reaches its peak in the afternoon sky.";
            case TimePhase.DUSK:
                return "The sun begins to set, painting the sky in hues of gold.";
            case TimePhase.EVENING:
                return "Evening settles in as darkness falls.";
            case TimePhase.NIGHT:
                return "Night has fallen. Stars appear in the darkened sky.";
            default:
                return "";
        }
    }

    private float RandomFloat()
    {
        return (float)rng.NextDouble();
    }

    private int RandomInt(int min, int max)
    {
        return min + rng.Next(max - min + 1);
    }
}
