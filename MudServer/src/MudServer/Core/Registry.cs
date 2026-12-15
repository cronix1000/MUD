namespace MudServer.Core;

// The central hub for managing entities and their components. It uses
// ComponentPools to store components in a cache-friendly, contiguous manner,
// enabling fast iteration and access.
public sealed class Registry
{
    private EntityID next_id = 1; // Start at 1, 0 could be a null/global entity

    // A map from a component's type to its ComponentPool.
    private readonly Dictionary<Type, IComponentPool> component_pools = new();

    // --- Entity Management ---

    public EntityID CreateEntity()
    {
        return next_id++;
    }

    public void DestroyEntity(EntityID entity)
    {
        // Notify all component pools that this entity is being destroyed.
        foreach (IComponentPool pool in component_pools.Values)
        {
            pool.OnEntityDestroyed(entity);
        }
    }

    // --- Component Management ---

    // Adds a component to an entity.
    // Returns the newly added component.
    public T AddComponent<T>(EntityID entity, T component) where T : class
    {
        return GetPool<T>().Add(entity, component);
    }

    // Adds a default-constructed component to an entity.
    public T AddComponent<T>(EntityID entity) where T : class, new()
    {
        return AddComponent(entity, new T());
    }

    // Gets a component for a given entity.
    // Returns the component, or null if the entity doesn't have one.
    public T? GetComponent<T>(EntityID entity) where T : class
    {
        ComponentPool<T> pool = GetPool<T>();
        if (pool.Has(entity))
        {
            return pool.Get(entity);
        }
        return null;
    }

    // Removes a component from an entity.
    public void RemoveComponent<T>(EntityID entity) where T : class
    {
        GetPool<T>().Remove(entity);
    }

    // Checks if an entity has a specific component.
    public bool HasComponent<T>(EntityID entity) where T : class
    {
        return GetPool<T>().Has(entity);
    }

    // Gets all components of a given type.
    public List<T> GetAllComponents<T>() where T : class
    {
        return GetPool<T>().GetComponents();
    }

    // --- Views and Iteration ---

    // Returns the entities that have a given component.
    // This is a simplified view for single-component iteration.
    public List<EntityID> view<T>() where T : class
    {
        return GetPool<T>().GetEntities();
    }

    // Gets (or creates) the component pool for a given component type.
    private ComponentPool<T> GetPool<T>() where T : class
    {
        if (!component_pools.TryGetValue(typeof(T), out IComponentPool? pool))
        {
            pool = new ComponentPool<T>();
            component_pools[typeof(T)] = pool;
        }

        // Downcast the interface reference to the concrete pool type.
        return (ComponentPool<T>)pool;
    }
}
