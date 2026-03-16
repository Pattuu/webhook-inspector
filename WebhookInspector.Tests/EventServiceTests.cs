namespace WebhookInspector.Tests;

public class EventServiceTests : IDisposable
{
    private readonly TestDb _testDb;

    public EventServiceTests()
    {
        _testDb = new TestDb();
    }

    public void Dispose() => _testDb.Dispose();

    // Factory helpers

    private EventService CreateSut(FakeHttpMessageHandler? handler = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") };
        var effectiveHandler = handler ?? new FakeHttpMessageHandler(response);
        return BuildService(effectiveHandler, out _);
    }

    private EventService CreateSutWithHandler(FakeHttpMessageHandler handler) => CreateSut(handler);

    private (EventService sut, Mock<IClientProxy> proxy) CreateSutCapturingHub()
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") };
        var sut = BuildService(new FakeHttpMessageHandler(response), out var proxy);
        return (sut, proxy);
    }

    private EventService BuildService(FakeHttpMessageHandler handler, out Mock<IClientProxy> proxy)
    {
        var client = new HttpClient(handler);
        var mockFactory = new Mock<IHttpClientFactory>();
        mockFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(client);

        var mockProxy = new Mock<IClientProxy>();
        mockProxy
            .Setup(p => p.SendCoreAsync(It.IsAny<string>(), It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var mockClients = new Mock<IHubClients>();
        mockClients.Setup(c => c.Group(It.IsAny<string>())).Returns(mockProxy.Object);

        var mockHub = new Mock<IHubContext<WebhookHub>>();
        mockHub.Setup(h => h.Clients).Returns(mockClients.Object);

        proxy = mockProxy;
        return new EventService(_testDb.Db, mockHub.Object, mockFactory.Object);
    }

    // Seed helpers

    private async Task<WebhookEndpoint> SeedEndpointAsync(bool pinned = false)
    {
        var ep = new WebhookEndpoint
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Name = "Test",
            CreatedAt = DateTime.UtcNow,
            IsPinned = pinned
        };
        _testDb.Db.Endpoints.Add(ep);
        await _testDb.Db.SaveChangesAsync();
        return ep;
    }

    private async Task<CapturedEvent> SeedEventAsync(
        string endpointId,
        string method = "POST",
        string body = "{}",
        string headersJson = "{}",
        bool isPinned = false,
        DateTime? receivedAt = null)
    {
        var ev = new CapturedEvent
        {
            Id = Guid.NewGuid().ToString("N")[..10],
            EndpointId = endpointId,
            ReceivedAtUtc = receivedAt ?? DateTime.UtcNow,
            Method = method,
            Path = "/hook",
            QueryString = "",
            HeadersJson = headersJson,
            Body = body,
            IsPinned = isPinned
        };
        _testDb.Db.Events.Add(ev);
        await _testDb.Db.SaveChangesAsync();
        return ev;
    }

    private static HttpContext MakeHttpContext(
        string method = "POST",
        string path = "/hook/test",
        string queryString = "",
        string body = "",
        Dictionary<string, string>? headers = null)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = method;
        ctx.Request.Path = path;
        ctx.Request.QueryString = string.IsNullOrEmpty(queryString)
            ? QueryString.Empty
            : new QueryString(queryString);
        ctx.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));

        if (headers != null)
            foreach (var (k, v) in headers)
                ctx.Request.Headers[k] = v;

        return ctx;
    }

    private static string HeadersJsonWith(Dictionary<string, string[]> headers)
        => JsonSerializer.Serialize(headers);

    // GetLatestForEndpointAsync

    [Fact]
    public async Task GetLatestForEndpointAsync_ReturnsEmpty_WhenNoEvents()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();

        var result = await sut.GetLatestForEndpointAsync(ep.Id, 10);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetLatestForEndpointAsync_ReturnsOrderedByReceivedAtDescending()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var now = DateTime.UtcNow;
        var ev1 = await SeedEventAsync(ep.Id, receivedAt: now.AddMinutes(-2));
        var ev2 = await SeedEventAsync(ep.Id, receivedAt: now.AddMinutes(-1));
        var ev3 = await SeedEventAsync(ep.Id, receivedAt: now);

        var result = await sut.GetLatestForEndpointAsync(ep.Id, 10);

        Assert.Equal(ev3.Id, result[0].Id);
        Assert.Equal(ev2.Id, result[1].Id);
        Assert.Equal(ev1.Id, result[2].Id);
    }

    [Fact]
    public async Task GetLatestForEndpointAsync_RespectsLimit()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        for (var i = 0; i < 5; i++)
            await SeedEventAsync(ep.Id);

        var result = await sut.GetLatestForEndpointAsync(ep.Id, 3);

        Assert.Equal(3, result.Count);
    }

    [Fact]
    public async Task GetLatestForEndpointAsync_ReturnsEmpty_ForUnknownEndpoint()
    {
        var sut = CreateSut();

        var result = await sut.GetLatestForEndpointAsync("nonexistent", 10);

        Assert.Empty(result);
    }

    // CountForEndpointAsync

    [Fact]
    public async Task CountForEndpointAsync_ReturnsZero_WhenNoEvents()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();

        Assert.Equal(0, await sut.CountForEndpointAsync(ep.Id));
    }

    [Fact]
    public async Task CountForEndpointAsync_ReturnsCorrectCount()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        await SeedEventAsync(ep.Id);
        await SeedEventAsync(ep.Id);
        await SeedEventAsync(ep.Id);

        Assert.Equal(3, await sut.CountForEndpointAsync(ep.Id));
    }

    [Fact]
    public async Task CountForEndpointAsync_OnlyCountsEventsForSpecifiedEndpoint()
    {
        var sut = CreateSut();
        var a = await SeedEndpointAsync();
        var b = await SeedEndpointAsync();
        await SeedEventAsync(a.Id);
        await SeedEventAsync(a.Id);
        await SeedEventAsync(b.Id);

        Assert.Equal(2, await sut.CountForEndpointAsync(a.Id));
    }

    // CountPinnedForEndpointAsync

    [Fact]
    public async Task CountPinnedForEndpointAsync_ReturnsZero_WhenNoPinnedEvents()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        await SeedEventAsync(ep.Id, isPinned: false);

        Assert.Equal(0, await sut.CountPinnedForEndpointAsync(ep.Id));
    }

    [Fact]
    public async Task CountPinnedForEndpointAsync_ReturnsCorrectCount()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        await SeedEventAsync(ep.Id, isPinned: true);
        await SeedEventAsync(ep.Id, isPinned: true);
        await SeedEventAsync(ep.Id, isPinned: false);

        Assert.Equal(2, await sut.CountPinnedForEndpointAsync(ep.Id));
    }

    [Fact]
    public async Task CountPinnedForEndpointAsync_OnlyCountsForSpecifiedEndpoint()
    {
        var sut = CreateSut();
        var a = await SeedEndpointAsync();
        var b = await SeedEndpointAsync();
        await SeedEventAsync(a.Id, isPinned: true);
        await SeedEventAsync(b.Id, isPinned: true);

        Assert.Equal(1, await sut.CountPinnedForEndpointAsync(a.Id));
    }

    // GetByIdAsync

    [Fact]
    public async Task GetByIdAsync_ReturnsEventWithEndpointLoaded_WhenExists()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id);

        var result = await sut.GetByIdAsync(ev.Id);

        Assert.NotNull(result);
        Assert.Equal(ev.Id, result.Id);
        Assert.NotNull(result.Endpoint);
        Assert.Equal(ep.Id, result.Endpoint.Id);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNull_WhenNotExists()
    {
        var sut = CreateSut();

        Assert.Null(await sut.GetByIdAsync("nonexistent"));
    }

    // GetEventSummariesAsync

    [Fact]
    public async Task GetEventSummariesAsync_ReturnsNull_WhenEndpointDoesNotExist()
    {
        var sut = CreateSut();

        Assert.Null(await sut.GetEventSummariesAsync("nonexistent", 10));
    }

    [Fact]
    public async Task GetEventSummariesAsync_ReturnsEmptyList_WhenNoEvents()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();

        var result = await sut.GetEventSummariesAsync(ep.Id, 10);

        Assert.NotNull(result);
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetEventSummariesAsync_ReturnsOrderedByReceivedAtDescending()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var now = DateTime.UtcNow;
        var ev1 = await SeedEventAsync(ep.Id, receivedAt: now.AddMinutes(-2));
        var ev2 = await SeedEventAsync(ep.Id, receivedAt: now.AddMinutes(-1));
        var ev3 = await SeedEventAsync(ep.Id, receivedAt: now);

        var result = await sut.GetEventSummariesAsync(ep.Id, 10);

        Assert.Equal(ev3.Id, result![0].Id);
        Assert.Equal(ev2.Id, result[1].Id);
        Assert.Equal(ev1.Id, result[2].Id);
    }

    [Fact]
    public async Task GetEventSummariesAsync_RespectsLimit()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        for (var i = 0; i < 5; i++)
            await SeedEventAsync(ep.Id);

        var result = await sut.GetEventSummariesAsync(ep.Id, 3);

        Assert.Equal(3, result!.Count);
    }

    [Fact]
    public async Task GetEventSummariesAsync_BodyLengthMatchesActualBody()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        await SeedEventAsync(ep.Id, body: "hello world");

        var result = await sut.GetEventSummariesAsync(ep.Id, 10);

        Assert.Equal("hello world".Length, result![0].BodyLength);
    }

    [Fact]
    public async Task GetEventSummariesAsync_BodyLengthIsZero_ForEmptyBody()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        await SeedEventAsync(ep.Id, body: "");

        var result = await sut.GetEventSummariesAsync(ep.Id, 10);

        Assert.Equal(0, result![0].BodyLength);
    }

    [Fact]
    public async Task GetEventSummariesAsync_MapsFields()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "DELETE");

        var result = await sut.GetEventSummariesAsync(ep.Id, 10);

        Assert.Equal(ev.Id, result![0].Id);
        Assert.Equal("DELETE", result[0].Method);
        Assert.Equal("/hook", result[0].Path);
    }

    // ReplayToUrlAsync

    [Fact]
    public async Task ReplayToUrlAsync_ThrowsKeyNotFoundException_ForUnknownEvent()
    {
        var sut = CreateSut();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            sut.ReplayToUrlAsync("nonexistent", "http://example.com", CancellationToken.None));
    }

    [Fact]
    public async Task ReplayToUrlAsync_ThrowsArgumentException_ForEmptyUrl()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            sut.ReplayToUrlAsync(ev.Id, "", CancellationToken.None));
    }

    [Fact]
    public async Task ReplayToUrlAsync_ThrowsArgumentException_ForWhitespaceUrl()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            sut.ReplayToUrlAsync(ev.Id, "   ", CancellationToken.None));
    }

    [Fact]
    public async Task ReplayToUrlAsync_ThrowsArgumentException_ForRelativeUrl()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            sut.ReplayToUrlAsync(ev.Id, "/relative/path", CancellationToken.None));
    }

    [Fact]
    public async Task ReplayToUrlAsync_ThrowsArgumentException_ForMalformedUrl()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            sut.ReplayToUrlAsync(ev.Id, "not-a-url", CancellationToken.None));
    }

    [Fact]
    public async Task ReplayToUrlAsync_SendsRequestToCorrectUrl()
    {
        var handler = new FakeHttpMessageHandler(OkResponse());
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "POST");

        await sut.ReplayToUrlAsync(ev.Id, "http://example.com/target", CancellationToken.None);

        Assert.Equal("http://example.com/target", handler.LastRequest!.RequestUri!.ToString());
    }

    [Fact]
    public async Task ReplayToUrlAsync_UsesOriginalHttpMethod()
    {
        var handler = new FakeHttpMessageHandler(OkResponse());
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "DELETE");

        await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.Equal("DELETE", handler.LastRequest!.Method.Method);
    }

    [Fact]
    public async Task ReplayToUrlAsync_SendsBodyForPost()
    {
        var handler = new FakeHttpMessageHandler(OkResponse());
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "POST", body: "{\"key\":\"value\"}");

        await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.NotNull(handler.LastRequest!.Content);
        var sent = await handler.LastRequest.Content!.ReadAsStringAsync();
        Assert.Equal("{\"key\":\"value\"}", sent);
    }

    [Fact]
    public async Task ReplayToUrlAsync_SendsBodyForPut()
    {
        var handler = new FakeHttpMessageHandler(OkResponse());
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "PUT", body: "{\"data\":1}");

        await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.NotNull(handler.LastRequest!.Content);
    }

    [Fact]
    public async Task ReplayToUrlAsync_SendsBodyForPatch()
    {
        var handler = new FakeHttpMessageHandler(OkResponse());
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "PATCH", body: "{\"field\":\"new\"}");

        await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.NotNull(handler.LastRequest!.Content);
    }

    [Fact]
    public async Task ReplayToUrlAsync_NoBodyForGet()
    {
        var handler = new FakeHttpMessageHandler(OkResponse());
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "GET", body: "some body text");

        await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.Null(handler.LastRequest!.Content);
    }

    [Fact]
    public async Task ReplayToUrlAsync_NoBodyForDelete()
    {
        var handler = new FakeHttpMessageHandler(OkResponse());
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "DELETE", body: "some body");

        await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.Null(handler.LastRequest!.Content);
    }

    [Fact]
    public async Task ReplayToUrlAsync_FiltersHostHeader()
    {
        var handler = new FakeHttpMessageHandler(OkResponse());
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var headers = HeadersJsonWith(new() { ["Host"] = ["original.host.com"], ["X-Custom"] = ["keep"] });
        var ev = await SeedEventAsync(ep.Id, method: "POST", headersJson: headers);

        await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.False(handler.LastRequest!.Headers.Contains("Host"));
    }

    [Fact]
    public async Task ReplayToUrlAsync_FiltersContentLengthHeader()
    {
        var handler = new FakeHttpMessageHandler(OkResponse());
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var headers = HeadersJsonWith(new() { ["Content-Length"] = ["42"], ["X-Custom"] = ["keep"] });
        var ev = await SeedEventAsync(ep.Id, method: "POST", body: "{\"a\":1}", headersJson: headers);

        await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        var contentLength = handler.LastRequest!.Content?.Headers.ContentLength;
        Assert.NotEqual(42, contentLength);
    }

    [Fact]
    public async Task ReplayToUrlAsync_ForwardsCustomHeaders()
    {
        var handler = new FakeHttpMessageHandler(OkResponse());
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var headers = HeadersJsonWith(new()
        {
            ["X-Signature"] = ["sha256=abc123"],
            ["X-Event-Type"] = ["push"]
        });
        var ev = await SeedEventAsync(ep.Id, method: "POST", headersJson: headers);

        await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.True(handler.LastRequest!.Headers.Contains("X-Signature"));
        Assert.True(handler.LastRequest.Headers.Contains("X-Event-Type"));
    }

    [Fact]
    public async Task ReplayToUrlAsync_ReturnsStatusCodeFromResponse()
    {
        var handler = new FakeHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("") });
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "POST");

        var outcome = await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.Equal(201, outcome.StatusCode);
    }

    [Fact]
    public async Task ReplayToUrlAsync_ReturnsResponseBody()
    {
        var handler = new FakeHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("response body") });
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "POST");

        var outcome = await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.Equal("response body", outcome.ResponseBody);
    }

    [Fact]
    public async Task ReplayToUrlAsync_TruncatesResponseBodyLongerThan4000Chars()
    {
        var longBody = new string('x', 4500);
        var handler = new FakeHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(longBody) });
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "POST");

        var outcome = await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.EndsWith("...(truncated)", outcome.ResponseBody);
        Assert.Equal(4000 + "...(truncated)".Length, outcome.ResponseBody.Length);
    }

    [Fact]
    public async Task ReplayToUrlAsync_DoesNotTruncateBodyExactly4000Chars()
    {
        var exactBody = new string('x', 4000);
        var handler = new FakeHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(exactBody) });
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "POST");

        var outcome = await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.Equal(4000, outcome.ResponseBody.Length);
        Assert.DoesNotContain("(truncated)", outcome.ResponseBody);
    }

    [Fact]
    public async Task ReplayToUrlAsync_DoesNotTruncateBodyUnder4000Chars()
    {
        var shortBody = new string('x', 100);
        var handler = new FakeHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(shortBody) });
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "POST");

        var outcome = await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.Equal(100, outcome.ResponseBody.Length);
    }

    [Fact]
    public async Task ReplayToUrlAsync_HandlesEmptyResponseBody()
    {
        var handler = new FakeHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NoContent) { Content = new StringContent("") });
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "POST");

        var outcome = await sut.ReplayToUrlAsync(ev.Id, "http://example.com", CancellationToken.None);

        Assert.Equal("", outcome.ResponseBody);
    }

    // ReplayAsync

    [Fact]
    public async Task ReplayAsync_Returns200_OnSuccess()
    {
        var sut = CreateSutWithHandler(new FakeHttpMessageHandler(OkResponse("ok")));
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "POST");

        var result = await sut.ReplayAsync(ev.Id, new ReplayRequest("http://example.com"));

        var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
        Assert.Equal(200, status.StatusCode);
    }

    [Fact]
    public async Task ReplayAsync_Returns404_ForUnknownEvent()
    {
        var sut = CreateSut();

        var result = await sut.ReplayAsync("nonexistent", new ReplayRequest("http://example.com"));

        var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
        Assert.Equal(404, status.StatusCode);
    }

    [Fact]
    public async Task ReplayAsync_Returns400_ForInvalidUrl()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id);

        var result = await sut.ReplayAsync(ev.Id, new ReplayRequest("not-a-url"));

        var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
        Assert.Equal(400, status.StatusCode);
    }

    [Fact]
    public async Task ReplayAsync_Returns504_OnTimeout()
    {
        var handler = new FakeHttpMessageHandler(_ => throw new OperationCanceledException());
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "POST");

        var result = await sut.ReplayAsync(ev.Id, new ReplayRequest("http://example.com"));

        var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
        Assert.Equal(504, status.StatusCode);
    }

    [Fact]
    public async Task ReplayAsync_Returns502_OnNetworkError()
    {
        var handler = new FakeHttpMessageHandler(_ => throw new HttpRequestException("Connection refused"));
        var sut = CreateSutWithHandler(handler);
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, method: "POST");

        var result = await sut.ReplayAsync(ev.Id, new ReplayRequest("http://example.com"));

        var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
        Assert.Equal(502, status.StatusCode);
    }

    // ToggleEventPinAsync

    [Fact]
    public async Task ToggleEventPinAsync_ReturnsFalse_WhenEventNotFound()
    {
        var sut = CreateSut();

        Assert.False(await sut.ToggleEventPinAsync("nonexistent", true, false, CancellationToken.None));
    }

    [Fact]
    public async Task ToggleEventPinAsync_ReturnsTrue_WhenAlreadyPinned_AndPinRequested()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync(pinned: true);
        var ev = await SeedEventAsync(ep.Id, isPinned: true);

        Assert.True(await sut.ToggleEventPinAsync(ev.Id, true, false, CancellationToken.None));
    }

    [Fact]
    public async Task ToggleEventPinAsync_ReturnsTrue_WhenAlreadyUnpinned_AndUnpinRequested()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id, isPinned: false);

        Assert.True(await sut.ToggleEventPinAsync(ev.Id, false, false, CancellationToken.None));
    }

    [Fact]
    public async Task ToggleEventPinAsync_UnpinsEvent_WhenCurrentlyPinned()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync(pinned: true);
        var ev = await SeedEventAsync(ep.Id, isPinned: true);

        var result = await sut.ToggleEventPinAsync(ev.Id, false, false, CancellationToken.None);

        Assert.True(result);
        var updated = await _testDb.Db.Events.FindAsync(ev.Id);
        Assert.False(updated!.IsPinned);
    }

    [Fact]
    public async Task ToggleEventPinAsync_EndpointStaysPinned_WhenEventUnpinned()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync(pinned: true);
        var ev = await SeedEventAsync(ep.Id, isPinned: true);

        await sut.ToggleEventPinAsync(ev.Id, false, false, CancellationToken.None);

        var updatedEndpoint = await _testDb.Db.Endpoints.FindAsync(ep.Id);
        Assert.True(updatedEndpoint!.IsPinned);
    }

    [Fact]
    public async Task ToggleEventPinAsync_PinsEvent_WhenEndpointAlreadyPinned_NoForce()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync(pinned: true);
        var ev = await SeedEventAsync(ep.Id, isPinned: false);

        var result = await sut.ToggleEventPinAsync(ev.Id, true, false, CancellationToken.None);

        Assert.True(result);
        var updated = await _testDb.Db.Events.FindAsync(ev.Id);
        Assert.True(updated!.IsPinned);
    }

    [Fact]
    public async Task ToggleEventPinAsync_ReturnsFalse_WhenEndpointNotPinned_NoForce()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync(pinned: false);
        var ev = await SeedEventAsync(ep.Id, isPinned: false);

        Assert.False(await sut.ToggleEventPinAsync(ev.Id, true, false, CancellationToken.None));
    }

    [Fact]
    public async Task ToggleEventPinAsync_EventStaysUnpinned_WhenEndpointNotPinned_NoForce()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync(pinned: false);
        var ev = await SeedEventAsync(ep.Id, isPinned: false);

        await sut.ToggleEventPinAsync(ev.Id, true, false, CancellationToken.None);

        var updated = await _testDb.Db.Events.FindAsync(ev.Id);
        Assert.False(updated!.IsPinned);
    }

    [Fact]
    public async Task ToggleEventPinAsync_PinsEventAndEndpoint_WhenEndpointNotPinned_Force()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync(pinned: false);
        var ev = await SeedEventAsync(ep.Id, isPinned: false);

        var result = await sut.ToggleEventPinAsync(ev.Id, true, true, CancellationToken.None);

        Assert.True(result);
        var updatedEvent = await _testDb.Db.Events.FindAsync(ev.Id);
        var updatedEndpoint = await _testDb.Db.Endpoints.FindAsync(ep.Id);
        Assert.True(updatedEvent!.IsPinned);
        Assert.True(updatedEndpoint!.IsPinned);
    }

    [Fact]
    public async Task ToggleEventPinAsync_DoesNotAffectOtherEvents()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync(pinned: true);
        var ev1 = await SeedEventAsync(ep.Id, isPinned: true);
        var ev2 = await SeedEventAsync(ep.Id, isPinned: true);

        await sut.ToggleEventPinAsync(ev1.Id, false, false, CancellationToken.None);

        var ev2Updated = await _testDb.Db.Events.FindAsync(ev2.Id);
        Assert.True(ev2Updated!.IsPinned);
    }

    // DeleteAsync

    [Fact]
    public async Task DeleteAsync_DeletesEvent()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id);

        await sut.DeleteAsync(ev.Id);

        Assert.Null(await _testDb.Db.Events.FindAsync(ev.Id));
    }

    [Fact]
    public async Task DeleteAsync_NoOpForNonExistentEvent()
    {
        var sut = CreateSut();

        var ex = await Record.ExceptionAsync(() => sut.DeleteAsync("nonexistent"));

        Assert.Null(ex);
    }

    [Fact]
    public async Task DeleteAsync_DoesNotDeleteEndpoint()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var ev = await SeedEventAsync(ep.Id);

        await sut.DeleteAsync(ev.Id);

        Assert.NotNull(await _testDb.Db.Endpoints.FindAsync(ep.Id));
    }

    [Fact]
    public async Task DeleteAsync_DoesNotDeleteOtherEvents()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var ev1 = await SeedEventAsync(ep.Id);
        var ev2 = await SeedEventAsync(ep.Id);

        await sut.DeleteAsync(ev1.Id);

        Assert.NotNull(await _testDb.Db.Events.FindAsync(ev2.Id));
    }

    // CaptureAsync

    [Fact]
    public async Task CaptureAsync_Returns404_ForUnknownEndpoint()
    {
        var sut = CreateSut();
        var ctx = MakeHttpContext();

        var result = await sut.CaptureAsync(ctx, "nonexistent");

        var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
        Assert.Equal(404, status.StatusCode);
    }

    [Fact]
    public async Task CaptureAsync_Returns202_ForKnownEndpoint()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var ctx = MakeHttpContext();

        var result = await sut.CaptureAsync(ctx, ep.Id);

        var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
        Assert.Equal(202, status.StatusCode);
    }

    [Fact]
    public async Task CaptureAsync_PersistsEventToDatabase()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();

        await sut.CaptureAsync(MakeHttpContext(), ep.Id);

        Assert.Equal(1, await _testDb.Db.Events.CountAsync());
    }

    [Fact]
    public async Task CaptureAsync_SetsCorrectEndpointId()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();

        await sut.CaptureAsync(MakeHttpContext(), ep.Id);

        var ev = await _testDb.Db.Events.FirstAsync();
        Assert.Equal(ep.Id, ev.EndpointId);
    }

    [Fact]
    public async Task CaptureAsync_CapturesBody()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();

        await sut.CaptureAsync(MakeHttpContext(body: "{\"key\":\"value\"}"), ep.Id);

        var ev = await _testDb.Db.Events.FirstAsync();
        Assert.Equal("{\"key\":\"value\"}", ev.Body);
    }

    [Fact]
    public async Task CaptureAsync_CapturesEmptyBody()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();

        await sut.CaptureAsync(MakeHttpContext(body: ""), ep.Id);

        var ev = await _testDb.Db.Events.FirstAsync();
        Assert.Equal("", ev.Body);
    }

    [Fact]
    public async Task CaptureAsync_CapturesHttpMethod()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();

        await sut.CaptureAsync(MakeHttpContext(method: "PUT"), ep.Id);

        var ev = await _testDb.Db.Events.FirstAsync();
        Assert.Equal("PUT", ev.Method);
    }

    [Fact]
    public async Task CaptureAsync_CapturesPath()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();

        await sut.CaptureAsync(MakeHttpContext(path: "/hook/abc123"), ep.Id);

        var ev = await _testDb.Db.Events.FirstAsync();
        Assert.Equal("/hook/abc123", ev.Path);
    }

    [Fact]
    public async Task CaptureAsync_CapturesQueryString()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();

        await sut.CaptureAsync(MakeHttpContext(queryString: "?event=push&ref=main"), ep.Id);

        var ev = await _testDb.Db.Events.FirstAsync();
        Assert.Equal("?event=push&ref=main", ev.QueryString);
    }

    [Fact]
    public async Task CaptureAsync_CapturesHeaders()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();

        await sut.CaptureAsync(MakeHttpContext(headers: new()
        {
            ["X-GitHub-Event"] = "push",
            ["Content-Type"] = "application/json"
        }), ep.Id);

        var ev = await _testDb.Db.Events.FirstAsync();
        var headers = JsonSerializer.Deserialize<Dictionary<string, string[]>>(ev.HeadersJson)!;
        Assert.True(headers.ContainsKey("X-GitHub-Event"));
        Assert.True(headers.ContainsKey("Content-Type"));
    }

    [Fact]
    public async Task CaptureAsync_EventIdIsTenCharacters()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();

        await sut.CaptureAsync(MakeHttpContext(), ep.Id);

        var ev = await _testDb.Db.Events.FirstAsync();
        Assert.Equal(10, ev.Id.Length);
    }

    [Fact]
    public async Task CaptureAsync_SetsReceivedAtUtc()
    {
        var sut = CreateSut();
        var ep = await SeedEndpointAsync();
        var before = DateTime.UtcNow;

        await sut.CaptureAsync(MakeHttpContext(), ep.Id);

        var ev = await _testDb.Db.Events.FirstAsync();
        Assert.True(ev.ReceivedAtUtc >= before);
    }

    [Fact]
    public async Task CaptureAsync_NotifiesSignalRGroupForEndpoint()
    {
        var (sut, proxy) = CreateSutCapturingHub();
        var ep = await SeedEndpointAsync();

        await sut.CaptureAsync(MakeHttpContext(), ep.Id);

        proxy.Verify(p => p.SendCoreAsync(
            "eventAdded",
            It.IsAny<object[]>(),
            It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task CaptureAsync_DoesNotPersistEvent_ForUnknownEndpoint()
    {
        var sut = CreateSut();

        await sut.CaptureAsync(MakeHttpContext(), "nonexistent");

        Assert.Equal(0, await _testDb.Db.Events.CountAsync());
    }

    // Helpers

    private static HttpResponseMessage OkResponse(string body = "") =>
        new(HttpStatusCode.OK) { Content = new StringContent(body) };
}
