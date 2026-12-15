using MudServer.Core;

namespace MudServer.Tests;

public class RegistryTests
{
    private sealed class Position
    {
        public int x;
        public int y;
    }

    private sealed class Name
    {
        public string value = "";
    }

    [Fact]
    public void CreateEntityStartsAtOneAndIncrements()
    {
        Registry registry = new();
        Assert.Equal(1, registry.CreateEntity());
        Assert.Equal(2, registry.CreateEntity());
        Assert.Equal(3, registry.CreateEntity());
    }

    [Fact]
    public void GetComponentReturnsNullWhenTheComponentIsAbsent()
    {
        Registry registry = new();
        EntityID entity = registry.CreateEntity();

        Assert.Null(registry.GetComponent<Position>(entity));
        Assert.False(registry.HasComponent<Position>(entity));
    }

    [Fact]
    public void AddComponentReturnsTheExistingComponentOnASecondAdd()
    {
        Registry registry = new();
        EntityID entity = registry.CreateEntity();

        Position first = registry.AddComponent(entity, new Position { x = 1, y = 1 });
        Position second = registry.AddComponent(entity, new Position { x = 5, y = 5 });

        Assert.Same(first, second);
        Assert.Equal(1, registry.GetComponent<Position>(entity)!.x);
        Assert.Single(registry.GetAllComponents<Position>());
    }

    [Fact]
    public void AddComponentWithoutAnInstanceCreatesADefaultOne()
    {
        Registry registry = new();
        EntityID entity = registry.CreateEntity();

        Name name = registry.AddComponent<Name>(entity);

        Assert.Same(name, registry.GetComponent<Name>(entity));
        Assert.Equal("", name.value);
    }

    [Fact]
    public void GetComponentReturnsALiveReference()
    {
        Registry registry = new();
        EntityID entity = registry.CreateEntity();
        Position stored = registry.AddComponent(entity, new Position { x = 1, y = 2 });

        Position? fetched = registry.GetComponent<Position>(entity);
        fetched!.x = 9;

        Assert.Equal(9, stored.x);
        Assert.Same(stored, registry.GetAllComponents<Position>()[0]);
    }

    [Fact]
    public void ViewListsEntitiesInInsertionOrder()
    {
        Registry registry = new();
        EntityID first = registry.CreateEntity();
        EntityID second = registry.CreateEntity();
        EntityID third = registry.CreateEntity();
        registry.AddComponent(second, new Position());
        registry.AddComponent(third, new Position());
        registry.AddComponent(first, new Position());

        Assert.Equal(new[] { second, third, first }, registry.view<Position>());
    }

    [Fact]
    public void RemoveComponentMovesTheLastComponentIntoTheVacatedSlot()
    {
        Registry registry = new();
        EntityID first = registry.CreateEntity();
        EntityID second = registry.CreateEntity();
        EntityID third = registry.CreateEntity();
        Position firstPosition = registry.AddComponent(first, new Position { x = 1, y = 1 });
        registry.AddComponent(second, new Position { x = 2, y = 2 });
        Position thirdPosition = registry.AddComponent(third, new Position { x = 3, y = 3 });

        registry.RemoveComponent<Position>(second);

        Assert.False(registry.HasComponent<Position>(second));
        Assert.Null(registry.GetComponent<Position>(second));
        Assert.Equal(new[] { first, third }, registry.view<Position>());
        Assert.Equal(new[] { firstPosition, thirdPosition }, registry.GetAllComponents<Position>());
        Assert.Same(thirdPosition, registry.GetComponent<Position>(third));

        registry.AddComponent(second, new Position { x = 4, y = 4 });
        Assert.Equal(new[] { first, third, second }, registry.view<Position>());
    }

    [Fact]
    public void ReferencesStayValidWhenAnotherComponentIsRemoved()
    {
        Registry registry = new();
        EntityID first = registry.CreateEntity();
        EntityID last = registry.CreateEntity();
        registry.AddComponent(first, new Position { x = 1, y = 1 });
        Position lastPosition = registry.AddComponent(last, new Position { x = 2, y = 2 });

        registry.RemoveComponent<Position>(first);

        Assert.Same(lastPosition, registry.GetComponent<Position>(last));
        Assert.Equal(2, lastPosition.x);
    }

    [Fact]
    public void RemoveComponentIgnoresAnAbsentComponent()
    {
        Registry registry = new();
        EntityID entity = registry.CreateEntity();

        registry.RemoveComponent<Position>(entity);

        Assert.False(registry.HasComponent<Position>(entity));
    }

    [Fact]
    public void DestroyEntityRemovesTheEntityFromEveryPool()
    {
        Registry registry = new();
        EntityID entity = registry.CreateEntity();
        EntityID survivor = registry.CreateEntity();
        registry.AddComponent(entity, new Position());
        registry.AddComponent<DestroyTag>(entity);
        registry.AddComponent(survivor, new Position());

        registry.DestroyEntity(entity);

        Assert.False(registry.HasComponent<Position>(entity));
        Assert.False(registry.HasComponent<DestroyTag>(entity));
        Assert.Equal(new[] { survivor }, registry.view<Position>());
        Assert.Equal(3, registry.CreateEntity());
    }

    [Fact]
    public void SparseEntriesGrowForLargeEntityIds()
    {
        Registry registry = new();
        EntityID small = registry.CreateEntity();
        EntityID large = 5000;

        Position largePosition = registry.AddComponent(large, new Position { x = 7, y = 7 });
        registry.AddComponent(small, new Position());

        Assert.Same(largePosition, registry.GetComponent<Position>(large));
        Assert.Equal(new[] { large, small }, registry.view<Position>());
    }
}
