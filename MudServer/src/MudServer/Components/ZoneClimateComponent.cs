namespace MudServer.Components;

public enum WeatherCondition : byte
{
    CLEAR = 0,
    PARTLY_CLOUDY,
    CLOUDY,
    OVERCAST,
    LIGHT_RAIN,
    HEAVY_RAIN,
    STORM,
    FOG,
    SNOW,
    COUNT // Keep last for array sizing
}

// Time of day phases
public enum TimePhase : byte
{
    NIGHT = 0,   // 0-4 hours
    DAWN,        // 4-6 hours
    MORNING,     // 6-12 hours
    AFTERNOON,   // 12-16 hours
    DUSK,        // 16-18 hours
    EVENING      // 18-24 hours
}

// Seasons
public enum Season : byte
{
    SPRING = 0,
    SUMMER,
    AUTUMN,
    WINTER
}

// Wind directions
public enum WindDirection : byte
{
    N = 0, NE, E, SE, S, SW, W, NW
}

// ZoneClimateComponent - Per-region/floor weather and time state
// Attached to a single "climate controller" entity per zone
// This allows different floors to have different weather/time
public sealed class ZoneClimateComponent
{
    public enum ClimateType : byte
    {
        TEMPERATE,      // Standard 4 seasons
        TROPICAL,       // Warm, wet seasons
        ARID,           // Hot, dry
        ARCTIC,         // Cold, snow
        UNDERGROUND,    // No weather, artificial light
        MAGICAL         // Special rules
    }

    // Time tracking (game time, not real time)
    public byte gameHour = 12;           // 0-23
    public byte gameDay = 1;             // 1-30 (per season)
    public byte gameMonth = 0;           // 0-3 (Spring, Summer, Autumn, Winter)
    public ushort gameYear = 1;          // Year counter
    public float timeAccumulator;        // Fractional hours (for smooth transitions)

    // Cached time phase (updated when hour changes)
    public TimePhase currentPhase = TimePhase.AFTERNOON;

    // Weather state
    public WeatherCondition currentWeather = WeatherCondition.CLEAR;
    public WeatherCondition targetWeather = WeatherCondition.CLEAR;    // For smooth transitions
    public float weatherTransition;           // 0.0 to 1.0 during change

    // Temperature in Fahrenheit (-50 to 150 typical range)
    public sbyte temperature = 70;

    // Wind
    public byte windSpeed = 5;          // 0-255 (mapped to 0-100+ mph)
    public WindDirection windDir = WindDirection.S;

    // Visibility (feet, 255 = unlimited)
    public byte visibility = 255;

    // Zone identification
    public string zoneId = "";         // Matches RegionComponent::region
    public string zoneName = "";       // Display name

    // Performance optimization: only update if players present
    public bool hasActivePlayers;
    public uint playerCount;
    public float timeSinceLastUpdate;  // Throttle updates for empty zones

    // Climate profile (for different zone types)
    public ClimateType climateType = ClimateType.TEMPERATE;

    // Indoor/outdoor flag (indoor zones don't get weather)
    public bool isOutdoor = true;
}

// ClimateEffect - Active environmental effect on an entity
// Lightweight struct for batch processing
public struct ClimateEffect
{
    public enum Type : byte
    {
        STEALTH_BONUS,
        STEALTH_PENALTY,
        FIRE_PENALTY,
        FIRE_BONUS,
        MOVEMENT_PENALTY,
        MOVEMENT_BONUS,
        ACCURACY_PENALTY,
        ACCURACY_BONUS
    }

    public Type type;
    public sbyte magnitude;           // Percentage (-100 to +100)
    public float duration;             // Seconds remaining
    public string source;         // "night", "rain", "storm", etc.
}

// EnvironmentalEffectComponent - Active climate effects on an entity
// Applied by WorldClimateSystem based on zone conditions
public sealed class EnvironmentalEffectComponent
{
    public const int MAX_EFFECTS = 8;  // Fixed size for performance
    public ClimateEffect[] effects = new ClimateEffect[MAX_EFFECTS];
    public byte effectCount;

    // Helper to add effect (returns false if full)
    public bool AddEffect(ClimateEffect effect)
    {
        if (effectCount >= MAX_EFFECTS) return false;
        effects[effectCount++] = effect;
        return true;
    }

    // Helper to remove effect at index
    public void RemoveEffect(int index)
    {
        if (index >= effectCount) return;
        // Shift remaining effects down
        for (int i = index; i < effectCount - 1; ++i)
        {
            effects[i] = effects[i + 1];
        }
        --effectCount;
    }

    // Clear all effects
    public void Clear()
    {
        effectCount = 0;
    }
}

// Helper functions for time/weather calculations
public static class ClimateUtils
{
    // Convert game hour to time phase
    public static TimePhase HourToPhase(byte hour)
    {
        if (hour < 4) return TimePhase.NIGHT;
        if (hour < 6) return TimePhase.DAWN;
        if (hour < 12) return TimePhase.MORNING;
        if (hour < 16) return TimePhase.AFTERNOON;
        if (hour < 18) return TimePhase.DUSK;
        return TimePhase.EVENING;
    }

    // Get phase name for display
    public static string PhaseToString(TimePhase phase)
    {
        switch (phase)
        {
            case TimePhase.NIGHT: return "Night";
            case TimePhase.DAWN: return "Dawn";
            case TimePhase.MORNING: return "Morning";
            case TimePhase.AFTERNOON: return "Afternoon";
            case TimePhase.DUSK: return "Dusk";
            case TimePhase.EVENING: return "Evening";
        }
        return "Unknown";
    }

    // Get weather name for display
    public static string WeatherToString(WeatherCondition weather)
    {
        switch (weather)
        {
            case WeatherCondition.CLEAR: return "Clear";
            case WeatherCondition.PARTLY_CLOUDY: return "Partly Cloudy";
            case WeatherCondition.CLOUDY: return "Cloudy";
            case WeatherCondition.OVERCAST: return "Overcast";
            case WeatherCondition.LIGHT_RAIN: return "Light Rain";
            case WeatherCondition.HEAVY_RAIN: return "Heavy Rain";
            case WeatherCondition.STORM: return "Storm";
            case WeatherCondition.FOG: return "Fog";
            case WeatherCondition.SNOW: return "Snow";
            default: return "Unknown";
        }
    }

    // Get season name
    public static string SeasonToString(Season season)
    {
        switch (season)
        {
            case Season.SPRING: return "Spring";
            case Season.SUMMER: return "Summer";
            case Season.AUTUMN: return "Autumn";
            case Season.WINTER: return "Winter";
        }
        return "Unknown";
    }

    // Calculate base temperature from season and time
    public static sbyte CalculateBaseTemperature(Season season, TimePhase phase)
    {
        int @base = 60;  // Base temperate

        // Season modifiers
        switch (season)
        {
            case Season.SPRING: @base = 55; break;
            case Season.SUMMER: @base = 80; break;
            case Season.AUTUMN: @base = 50; break;
            case Season.WINTER: @base = 30; break;
        }

        // Time of day modifiers
        switch (phase)
        {
            case TimePhase.NIGHT: @base -= 10; break;
            case TimePhase.DAWN: @base -= 5; break;
            case TimePhase.MORNING: @base += 5; break;
            case TimePhase.AFTERNOON: @base += 10; break;
            case TimePhase.DUSK: @base += 5; break;
            case TimePhase.EVENING: @base -= 5; break;
        }

        return (sbyte)@base;
    }
}
