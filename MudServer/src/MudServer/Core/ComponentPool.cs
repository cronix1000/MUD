namespace MudServer.Core;

// A cache-friendly, high-performance storage for a single component type.
//
// This class uses a sparse set data structure to achieve O(1) amortized time complexity
// for component access, addition, and removal, while storing components contiguously
// for extremely fast iteration.
public sealed class ComponentPool<T> : IComponentPool where T : class
{
    // "Dense" array: Tightly packed components for cache-friendly iteration.
    private readonly List<T> components = new();

    // "Dense" array: The entity ID corresponding to each component.
    private readonly List<EntityID> packed_entities = new();

    // "Sparse" array: Maps an EntityID to its index in the dense arrays.
    // An index of -1 means the entity does not have the component.
    private readonly List<int> sparse_map = new();

    // Adds a component for a given entity.
    // Returns the newly added component.
    public T Add(EntityID entity, T component)
    {
        if (Has(entity))
        {
            return Get(entity);
        }

        // Resize sparse map if the entity ID is out of bounds
        if (entity >= sparse_map.Count)
        {
            for (int i = sparse_map.Count; i <= entity; ++i)
            {
                sparse_map.Add(-1);
            }
        }

        // Add the component and entity to the end of the dense, packed arrays
        sparse_map[entity] = components.Count;
        components.Add(component);
        packed_entities.Add(entity);
        return components[^1];
    }

    // Gets the component for a given entity.
    public T Get(EntityID entity)
    {
        // Note: For performance, this performs no safety checks.
        return components[sparse_map[entity]];
    }

    // Checks if an entity has a component in this pool.
    public bool Has(EntityID entity)
    {
        return entity >= 0 && entity < sparse_map.Count && sparse_map[entity] != -1;
    }

    // Removes a component from an entity.
    public void Remove(EntityID entity)
    {
        if (!Has(entity))
        {
            return;
        }

        // To remove an element from a packed array without invalidating indices,
        // we move the *last* element into the slot of the one being removed.

        // 1. Get the dense index of the component to remove.
        int dense_index_to_remove = sparse_map[entity];

        // 2. Get the entity and component at the end of the packed arrays.
        EntityID last_entity = packed_entities[^1];
        T last_component = components[^1];

        // 3. Move the last element into the place of the one being removed.
        components[dense_index_to_remove] = last_component;
        packed_entities[dense_index_to_remove] = last_entity;

        // 4. Update the sparse map to point the moved entity to its new location.
        sparse_map[last_entity] = dense_index_to_remove;

        // 5. Invalidate the sparse entry for the removed entity.
        sparse_map[entity] = -1;

        // 6. Shrink the packed arrays.
        components.RemoveAt(components.Count - 1);
        packed_entities.RemoveAt(packed_entities.Count - 1);
    }

    public void OnEntityDestroyed(EntityID entity)
    {
        if (Has(entity))
        {
            Remove(entity);
        }
    }

    public List<T> GetComponents()
    {
        return components;
    }

    public List<EntityID> GetEntities()
    {
        return packed_entities;
    }
}
