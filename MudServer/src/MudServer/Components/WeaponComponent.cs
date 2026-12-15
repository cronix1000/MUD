namespace MudServer.Components;

public sealed class WeaponComponent
{
    public string templateID = "";

    public int minDamage = 0;
    public int maxDamage = 0;
    public string damageType = "blunt";

    public float strScaling = 0.0f;
    public float dexScaling = 0.0f;
    public float intScaling = 0.0f;

    public string alignmentType = "none";
    public float alignmentScaling = 0.0f;

    public int maxRange = 1;

    public string defaultSkillTemplate = "";

    public float baseWindup = 1.0f;
    public string scalingStat = "";
    public float scalingFactor = 0.02f;

    public bool twoHanded = false;
}
