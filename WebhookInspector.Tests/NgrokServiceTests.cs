namespace WebhookInspector.Tests;

public class NgrokServiceTests
{
    // Factory helpers

    private static NgrokService CreateSut(FakeHttpMessageHandler handler)
    {
        var client = new HttpClient(handler);
        var mockFactory = new Mock<IHttpClientFactory>();
        mockFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(client);
        return new NgrokService(mockFactory.Object);
    }

    private static HttpResponseMessage TunnelResponse(params string[] publicUrls)
    {
        var body = JsonSerializer.Serialize(new
        {
            tunnels = publicUrls.Select(url => new { public_url = url }).ToArray()
        });

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
    }

    // GetPublicUrlAsync

    [Fact]
    public async Task GetPublicUrlAsync_ReturnsHttpsUrl_WhenNgrokIsRunning()
    {
        var sut = CreateSut(new FakeHttpMessageHandler(
            TunnelResponse("https://abc123.ngrok-free.app")));

        var result = await sut.GetPublicUrlAsync();

        Assert.Equal("https://abc123.ngrok-free.app", result);
    }

    [Fact]
    public async Task GetPublicUrlAsync_ReturnsNull_WhenNgrokIsNotRunning()
    {
        var sut = CreateSut(new FakeHttpMessageHandler(
            _ => throw new HttpRequestException("Connection refused")));

        var result = await sut.GetPublicUrlAsync();

        Assert.Null(result);
    }

    [Fact]
    public async Task GetPublicUrlAsync_ReturnsNull_WhenTunnelListIsEmpty()
    {
        var sut = CreateSut(new FakeHttpMessageHandler(TunnelResponse()));

        var result = await sut.GetPublicUrlAsync();

        Assert.Null(result);
    }

    [Fact]
    public async Task GetPublicUrlAsync_ReturnsNull_WhenOnlyHttpTunnelExists()
    {
        var sut = CreateSut(new FakeHttpMessageHandler(
            TunnelResponse("http://abc123.ngrok-free.app")));

        var result = await sut.GetPublicUrlAsync();

        Assert.Null(result);
    }

    [Fact]
    public async Task GetPublicUrlAsync_ReturnsHttpsUrl_WhenBothHttpAndHttpsTunnelsExist()
    {
        var sut = CreateSut(new FakeHttpMessageHandler(TunnelResponse(
            "https://abc123.ngrok-free.app",
            "http://abc123.ngrok-free.app")));

        var result = await sut.GetPublicUrlAsync();

        Assert.Equal("https://abc123.ngrok-free.app", result);
    }

    [Fact]
    public async Task GetPublicUrlAsync_ReturnsNull_WhenRequestTimesOut()
    {
        var sut = CreateSut(new FakeHttpMessageHandler(
            _ => throw new TaskCanceledException()));

        var result = await sut.GetPublicUrlAsync();

        Assert.Null(result);
    }

    [Fact]
    public async Task GetPublicUrlAsync_ReturnsNull_WhenResponseIsInvalidJson()
    {
        var sut = CreateSut(new FakeHttpMessageHandler(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("not-valid-json", Encoding.UTF8, "application/json")
            }));

        var result = await sut.GetPublicUrlAsync();

        Assert.Null(result);
    }
}
