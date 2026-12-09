using System.Net;
using System.Text;
using Jellyfin.Plugin.BoxHarbor.Configuration;
using Jellyfin.Plugin.BoxHarbor.Horizon;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.BoxHarbor.Tests;

public class BoxHarborFiltersTests
{
    /// <summary>Answers every request with one fixed reply, counting them.</summary>
    private sealed class Reply : HttpMessageHandler
    {
        private readonly Func<HttpResponseMessage> _make;

        public Reply(Func<HttpResponseMessage> make) => _make = make;

        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(_make());
        }
    }

    private sealed class Factory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;

        public Factory(HttpMessageHandler handler) => _handler = handler;

        public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
    }

    private static BoxHarborFilters Filters(Reply reply)
        => new(new Factory(reply), NullLogger<BoxHarborFilters>.Instance);

    private static PluginConfiguration Config(params int[] hidden)
        => new() { BoxHarborUrl = "http://boxharbor.test", HiddenTags = hidden, Region = "gb" };

    [Fact]
    public async Task UsesBoxHarborsFiltersWhenItAnswers()
    {
        var reply = new Reply(() => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"hiddenGenres\":[-1,27],\"hideInTheatres\":true,\"region\":\"US\"}", Encoding.UTF8, "application/json"),
        });
        var filters = Filters(reply);

        var got = await filters.GetAsync(Config(-5), CancellationToken.None);

        Assert.True(got.FromBoxHarbor);
        Assert.Equal(new[] { -1, 27 }, got.HiddenTags);
        Assert.Equal("US", got.Region);

        // Kept: the second page doesn't ask again.
        await filters.GetAsync(Config(-5), CancellationToken.None);
        Assert.Equal(1, reply.Calls);
    }

    [Fact]
    public async Task FallsBackToTheDashboardsFiltersAsTheyAreNow()
    {
        var reply = new Reply(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var filters = Filters(reply);

        var first = await filters.GetAsync(Config(-1), CancellationToken.None);
        Assert.False(first.FromBoxHarbor);
        Assert.Equal(new[] { -1 }, first.HiddenTags);
        Assert.Equal("GB", first.Region);

        // A change on the dashboard shows at once, not after BoxHarbor's
        // 10-minute retry wait, and the down BoxHarbor isn't asked again.
        var second = await filters.GetAsync(Config(-1, 27), CancellationToken.None);
        Assert.Equal(new[] { -1, 27 }, second.HiddenTags);
        Assert.Equal(1, reply.Calls);
    }

    [Fact]
    public async Task NoAddressMeansTheDashboardsFiltersAndNoRequest()
    {
        var reply = new Reply(() => throw new InvalidOperationException("shouldn't be asked"));
        var config = Config(-2);
        config.BoxHarborUrl = " ";

        var got = await Filters(reply).GetAsync(config, CancellationToken.None);

        Assert.False(got.FromBoxHarbor);
        Assert.Equal(0, reply.Calls);
    }

    [Theory]
    [InlineData("2160p", 18_200_000_000L, 412, null, "4K · 1337x · 18.2 GB · 412 seeds")]
    [InlineData("Other", 700_000_000L, null, "French", "Unlabeled · 1337x · 700 MB · French")]
    public void LabelsAReleaseInOneLine(string quality, long size, int? seeders, string? language, string label)
    {
        var release = new FilmRelease { Quality = quality, Indexer = "1337x", SizeBytes = size, Seeders = seeders, Language = language };
        Assert.Equal(label, release.Label());
    }
}
