namespace MudServer.Components;

// Which glyph of VisualComponent an entity currently renders:
// 0 = symbol, 1 = secondarySymbol, 2 = tertiarySymbol.
public sealed class VisualStateComponent
{
    public int state = 0;
}

// Tag: add after mutating VisualStateComponent to trigger a map refresh
// for every client in the entity's room.
public sealed class VisualStateChangedComponent
{
}
