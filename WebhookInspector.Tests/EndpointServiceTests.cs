namespace WebhookInspector.Tests;

public class EndpointServiceTests : IDisposable
{
    private readonly TestDb _testDb;
    private readonly EndpointService _sut;

    public EndpointServiceTests()
    {
        _testDb = new TestDb();
        _sut = new EndpointService(_testDb.Db);
    }

    public void Dispose() => _testDb.Dispose();

    // GetByIdAsync

    [Fact]
    public async Task GetByIdAsync_ReturnsEndpoint_WhenExists()
    {
        var seeded = await _sut.CreateAsync("Test");

        var result = await _sut.GetByIdAsync(seeded.Id);

        Assert.NotNull(result);
        Assert.Equal(seeded.Id, result.Id);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNull_WhenNotExists()
    {
        var result = await _sut.GetByIdAsync("doesntexist");

        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNull_ForEmptyId()
    {
        var result = await _sut.GetByIdAsync("");

        Assert.Null(result);
    }

    // GetLatestAsync

    [Fact]
    public async Task GetLatestAsync_ReturnsEmptyList_WhenNoEndpoints()
    {
        var result = await _sut.GetLatestAsync(10);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetLatestAsync_ReturnsOrderedByCreatedAtDescending()
    {
        var first = await _sut.CreateAsync("First");
        await Task.Delay(5);
        var second = await _sut.CreateAsync("Second");
        await Task.Delay(5);
        var third = await _sut.CreateAsync("Third");

        var result = await _sut.GetLatestAsync(10);

        Assert.Equal(third.Id, result[0].Id);
        Assert.Equal(second.Id, result[1].Id);
        Assert.Equal(first.Id, result[2].Id);
    }

    [Fact]
    public async Task GetLatestAsync_RespectsLimit()
    {
        for (var i = 0; i < 5; i++)
            await _sut.CreateAsync($"Endpoint {i}");

        var result = await _sut.GetLatestAsync(3);

        Assert.Equal(3, result.Count);
    }

    [Fact]
    public async Task GetLatestAsync_ReturnsAll_WhenCountBelowLimit()
    {
        await _sut.CreateAsync("A");
        await _sut.CreateAsync("B");

        var result = await _sut.GetLatestAsync(10);

        Assert.Equal(2, result.Count);
    }

    // CreateAsync

    [Fact]
    public async Task CreateAsync_PersistsEndpointToDatabase()
    {
        await _sut.CreateAsync("Test");

        Assert.Equal(1, await _testDb.Db.Endpoints.CountAsync());
    }

    [Fact]
    public async Task CreateAsync_IdIsEightCharacters()
    {
        var result = await _sut.CreateAsync("Test");

        Assert.Equal(8, result.Id.Length);
    }

    [Fact]
    public async Task CreateAsync_GeneratesUniqueIds()
    {
        var a = await _sut.CreateAsync("A");
        var b = await _sut.CreateAsync("B");

        Assert.NotEqual(a.Id, b.Id);
    }

    [Fact]
    public async Task CreateAsync_StoresProvidedName()
    {
        var result = await _sut.CreateAsync("My Webhook");

        Assert.Equal("My Webhook", result.Name);
    }

    [Fact]
    public async Task CreateAsync_StoresNullWhenNameIsNull()
    {
        var result = await _sut.CreateAsync(null);

        Assert.Null(result.Name);
    }

    [Fact]
    public async Task CreateAsync_StoresNullWhenNameIsWhitespace()
    {
        var result = await _sut.CreateAsync("   ");

        Assert.Null(result.Name);
    }

    [Fact]
    public async Task CreateAsync_StoresNullWhenNameIsEmpty()
    {
        var result = await _sut.CreateAsync("");

        Assert.Null(result.Name);
    }

    [Fact]
    public async Task CreateAsync_TrimsLeadingAndTrailingWhitespace()
    {
        var result = await _sut.CreateAsync("  My Webhook  ");

        Assert.Equal("My Webhook", result.Name);
    }

    [Fact]
    public async Task CreateAsync_SetsCreatedAtToUtc()
    {
        var before = DateTime.UtcNow;
        var result = await _sut.CreateAsync("Test");
        var after = DateTime.UtcNow;

        Assert.InRange(result.CreatedAt, before, after);
    }

    [Fact]
    public async Task CreateAsync_IsPinnedDefaultsFalse()
    {
        var result = await _sut.CreateAsync("Test");

        Assert.False(result.IsPinned);
    }

    [Fact]
    public async Task CreateAsync_ReturnsPersistedEntity()
    {
        var result = await _sut.CreateAsync("Test");

        var fromDb = await _testDb.Db.Endpoints.FindAsync(result.Id);
        Assert.NotNull(fromDb);
        Assert.Equal(result.Id, fromDb.Id);
    }

    // DeleteAllAsync

    [Fact]
    public async Task DeleteAllAsync_DeletesAllEndpoints()
    {
        await _sut.CreateAsync("A");
        await _sut.CreateAsync("B");
        await _sut.CreateAsync("C");

        await _sut.DeleteAllAsync();

        Assert.Equal(0, await _testDb.Db.Endpoints.CountAsync());
    }

    [Fact]
    public async Task DeleteAllAsync_DeletesAllEvents()
    {
        var endpoint = await _sut.CreateAsync("A");
        _testDb.Db.Events.Add(MakeEvent(endpoint.Id));
        _testDb.Db.Events.Add(MakeEvent(endpoint.Id));
        await _testDb.Db.SaveChangesAsync();

        await _sut.DeleteAllAsync();

        Assert.Equal(0, await _testDb.Db.Events.CountAsync());
    }

    [Fact]
    public async Task DeleteAllAsync_NoErrorWhenAlreadyEmpty()
    {
        var ex = await Record.ExceptionAsync(() => _sut.DeleteAllAsync());

        Assert.Null(ex);
    }

    // DeleteAsync

    [Fact]
    public async Task DeleteAsync_DeletesEndpoint()
    {
        var endpoint = await _sut.CreateAsync("Test");

        await _sut.DeleteAsync(endpoint.Id);

        Assert.Null(await _sut.GetByIdAsync(endpoint.Id));
    }

    [Fact]
    public async Task DeleteAsync_CascadesToChildEvents()
    {
        var endpoint = await _sut.CreateAsync("Test");
        _testDb.Db.Events.Add(MakeEvent(endpoint.Id));
        _testDb.Db.Events.Add(MakeEvent(endpoint.Id));
        await _testDb.Db.SaveChangesAsync();

        await _sut.DeleteAsync(endpoint.Id);

        Assert.Equal(0, await _testDb.Db.Events.CountAsync());
    }

    [Fact]
    public async Task DeleteAsync_DoesNotDeleteOtherEndpoints()
    {
        var a = await _sut.CreateAsync("A");
        var b = await _sut.CreateAsync("B");

        await _sut.DeleteAsync(a.Id);

        Assert.NotNull(await _sut.GetByIdAsync(b.Id));
    }

    [Fact]
    public async Task DeleteAsync_DoesNotDeleteEventsOfOtherEndpoints()
    {
        var a = await _sut.CreateAsync("A");
        var b = await _sut.CreateAsync("B");
        _testDb.Db.Events.Add(MakeEvent(b.Id));
        await _testDb.Db.SaveChangesAsync();

        await _sut.DeleteAsync(a.Id);

        Assert.Equal(1, await _testDb.Db.Events.CountAsync());
    }

    [Fact]
    public async Task DeleteAsync_NoOpForNonExistentId()
    {
        var ex = await Record.ExceptionAsync(() => _sut.DeleteAsync("nonexistent"));

        Assert.Null(ex);
    }

    // ToggleEndpointPinAsync

    [Fact]
    public async Task ToggleEndpointPinAsync_ReturnsFalse_WhenEndpointNotFound()
    {
        var result = await _sut.ToggleEndpointPinAsync("nonexistent", true, false, CancellationToken.None);

        Assert.False(result);
    }

    [Fact]
    public async Task ToggleEndpointPinAsync_ReturnsTrue_WhenAlreadyPinned_AndPinRequested()
    {
        var endpoint = await _sut.CreateAsync("Test");
        await PinEndpointDirectly(endpoint.Id);

        var result = await _sut.ToggleEndpointPinAsync(endpoint.Id, true, false, CancellationToken.None);

        Assert.True(result);
    }

    [Fact]
    public async Task ToggleEndpointPinAsync_ReturnsTrue_WhenAlreadyUnpinned_AndUnpinRequested()
    {
        var endpoint = await _sut.CreateAsync("Test");

        var result = await _sut.ToggleEndpointPinAsync(endpoint.Id, false, false, CancellationToken.None);

        Assert.True(result);
    }

    [Fact]
    public async Task ToggleEndpointPinAsync_PinsEndpoint_WhenUnpinned_NoPinnedEvents_NoForce()
    {
        var endpoint = await _sut.CreateAsync("Test");

        await _sut.ToggleEndpointPinAsync(endpoint.Id, true, false, CancellationToken.None);

        var updated = await _testDb.Db.Endpoints.FindAsync(endpoint.Id);
        Assert.True(updated!.IsPinned);
    }

    [Fact]
    public async Task ToggleEndpointPinAsync_UnpinsEndpoint_WhenPinned_NoPinnedEvents_NoForce()
    {
        var endpoint = await _sut.CreateAsync("Test");
        await PinEndpointDirectly(endpoint.Id);

        await _sut.ToggleEndpointPinAsync(endpoint.Id, false, false, CancellationToken.None);

        var updated = await _testDb.Db.Endpoints.FindAsync(endpoint.Id);
        Assert.False(updated!.IsPinned);
    }

    [Fact]
    public async Task ToggleEndpointPinAsync_ReturnsFalse_WhenHasPinnedEvents_NoForce()
    {
        var endpoint = await _sut.CreateAsync("Test");
        await PinEndpointDirectly(endpoint.Id);
        _testDb.Db.Events.Add(MakeEvent(endpoint.Id, isPinned: true));
        await _testDb.Db.SaveChangesAsync();

        var result = await _sut.ToggleEndpointPinAsync(endpoint.Id, false, false, CancellationToken.None);

        Assert.False(result);
    }

    [Fact]
    public async Task ToggleEndpointPinAsync_EndpointStaysPinned_WhenBlockedByPinnedEvents()
    {
        var endpoint = await _sut.CreateAsync("Test");
        await PinEndpointDirectly(endpoint.Id);
        _testDb.Db.Events.Add(MakeEvent(endpoint.Id, isPinned: true));
        await _testDb.Db.SaveChangesAsync();

        await _sut.ToggleEndpointPinAsync(endpoint.Id, false, false, CancellationToken.None);

        var updated = await _testDb.Db.Endpoints.FindAsync(endpoint.Id);
        Assert.True(updated!.IsPinned);
    }

    [Fact]
    public async Task ToggleEndpointPinAsync_Force_UnpinsEndpointAndAllPinnedEvents()
    {
        var endpoint = await _sut.CreateAsync("Test");
        await PinEndpointDirectly(endpoint.Id);
        _testDb.Db.Events.Add(MakeEvent(endpoint.Id, isPinned: true));
        _testDb.Db.Events.Add(MakeEvent(endpoint.Id, isPinned: true));
        _testDb.Db.Events.Add(MakeEvent(endpoint.Id, isPinned: false));
        await _testDb.Db.SaveChangesAsync();

        var result = await _sut.ToggleEndpointPinAsync(endpoint.Id, false, true, CancellationToken.None);

        Assert.True(result);
        var updated = await _testDb.Db.Endpoints.FindAsync(endpoint.Id);
        Assert.False(updated!.IsPinned);
        Assert.Equal(0, await _testDb.Db.Events.CountAsync(e => e.IsPinned));
    }

    [Fact]
    public async Task ToggleEndpointPinAsync_Force_UnpinsEndpoint_WhenNoPinnedEvents()
    {
        var endpoint = await _sut.CreateAsync("Test");
        await PinEndpointDirectly(endpoint.Id);
        _testDb.Db.Events.Add(MakeEvent(endpoint.Id, isPinned: false));
        await _testDb.Db.SaveChangesAsync();

        var result = await _sut.ToggleEndpointPinAsync(endpoint.Id, false, true, CancellationToken.None);

        Assert.True(result);
        var updated = await _testDb.Db.Endpoints.FindAsync(endpoint.Id);
        Assert.False(updated!.IsPinned);
    }

    [Fact]
    public async Task ToggleEndpointPinAsync_Force_DoesNotAffectOtherEndpoints()
    {
        var a = await _sut.CreateAsync("A");
        var b = await _sut.CreateAsync("B");
        await PinEndpointDirectly(a.Id);
        await PinEndpointDirectly(b.Id);
        _testDb.Db.Events.Add(MakeEvent(a.Id, isPinned: true));
        _testDb.Db.Events.Add(MakeEvent(b.Id, isPinned: true));
        await _testDb.Db.SaveChangesAsync();

        await _sut.ToggleEndpointPinAsync(a.Id, false, true, CancellationToken.None);

        var bUpdated = await _testDb.Db.Endpoints.FindAsync(b.Id);
        Assert.True(bUpdated!.IsPinned);
        var bEvent = await _testDb.Db.Events.FirstAsync(e => e.EndpointId == b.Id);
        Assert.True(bEvent.IsPinned);
    }

    // Helpers

    private static CapturedEvent MakeEvent(string endpointId, bool isPinned = false) => new()
    {
        Id = Guid.NewGuid().ToString("N")[..10],
        EndpointId = endpointId,
        ReceivedAtUtc = DateTime.UtcNow,
        Method = "POST",
        Path = "/hook",
        QueryString = "",
        HeadersJson = "{}",
        Body = "",
        IsPinned = isPinned
    };

    private async Task PinEndpointDirectly(string endpointId)
    {
        var ep = await _testDb.Db.Endpoints.FindAsync(endpointId);
        ep!.IsPinned = true;
        await _testDb.Db.SaveChangesAsync();
        _testDb.Db.Entry(ep).State = EntityState.Detached;
    }
}
