namespace MudServer.Core;

// ============================================================================
// TAG COMPONENTS
// ============================================================================
// Tag components are empty classes used to mark entities for specific behaviors.
// They have no data, only their presence matters.

// Marks entities that have died
// Used by RespawnSystem to detect mob deaths
public sealed class DeadTag
{
}

// Marks entities for destruction
// Used by CleanUpSystem to remove entities from the game
public sealed class DestroyTag
{
}
