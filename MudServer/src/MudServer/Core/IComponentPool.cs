namespace MudServer.Core;

// This base interface allows the Registry to manage a collection of
// different ComponentPool<T> types through a common reference.
public interface IComponentPool
{
    // Notifies the pool when an entity is destroyed.
    void OnEntityDestroyed(EntityID entity);
}
