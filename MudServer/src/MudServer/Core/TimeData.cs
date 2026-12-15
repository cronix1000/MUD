namespace MudServer.Core;

public sealed class TimeData
{
    public double globalTime = 0.0; // Total seconds since server start (Use double!)
    public float deltaTime = 0.0f;  // Time passed since last frame (float is fine here)
}
