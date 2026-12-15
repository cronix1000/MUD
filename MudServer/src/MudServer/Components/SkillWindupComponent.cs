namespace MudServer.Components;

public sealed class SkillWindupComponent
{
    public float timeLeft;
    public int skillID;   // The script knows what to do
    public int targetID;  // The script knows who to hit/heal
}
