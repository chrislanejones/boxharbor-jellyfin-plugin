using Jellyfin.Plugin.BoxHarbor.Api;
using Jellyfin.Plugin.BoxHarbor.Configuration;
using Jellyfin.Plugin.BoxHarbor.Horizon;
using Xunit;

namespace Jellyfin.Plugin.BoxHarbor.Tests;

public class HorizonRulesTests
{
    private static TmdbTitle T(int id, string kind, int[] genres, string lang)
        => new(id, kind, $"t{id}", "2026", null, "https://image.tmdb.org/t/p/w342/x.jpg", Tags.WithTags(genres, lang));

    [Fact]
    public void JapaneseAnimationIsAnimeNotJapanese()
    {
        var tags = Tags.WithTags(new[] { 16 }, "ja");
        Assert.Contains(Tags.Anime, tags);
        Assert.DoesNotContain(-3, tags);
    }

    [Fact]
    public void JapaneseLiveActionIsJapanese()
    {
        Assert.Contains(-3, Tags.WithTags(new[] { 18 }, "ja"));
    }

    [Theory]
    [InlineData("ko")]
    [InlineData("ja")]
    [InlineData("zh")]
    [InlineData("cn")]
    [InlineData("hi")]
    [InlineData("ta")]
    [InlineData("th")]
    public void DefaultsHideAsianTitles(string lang)
    {
        var config = new PluginConfiguration();
        Assert.True(Tags.IsHidden(Tags.WithTags(new[] { 18 }, lang), config.HiddenTags));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("fr")]
    [InlineData("es")]
    public void DefaultsKeepOtherLanguages(string lang)
    {
        var config = new PluginConfiguration();
        Assert.False(Tags.IsHidden(Tags.WithTags(new[] { 18 }, lang), config.HiddenTags));
    }

    [Fact]
    public void DefaultsMatchTheDellPlusAsianOff()
    {
        var config = new PluginConfiguration();
        Assert.True(config.HideInTheatres);
        Assert.True(config.RokuOnly);
        Assert.Equal(new[] { -1, -2, -3, -4, -5, -6 }, config.HiddenTags);
    }

    [Fact]
    public void InterleavesByRankAndFilters()
    {
        var movies = new[] { T(1, "movie", new[] { 28 }, "en"), T(2, "movie", new[] { 28 }, "ko"), T(3, "movie", new[] { 18 }, "en") };
        var shows = new[] { T(10, "tv", new[] { 18 }, "en"), T(11, "tv", new[] { 16 }, "ja") };
        var inTheatres = new HashSet<int> { 3, 10 };

        var row = HorizonPanel.Select(movies, shows, inTheatres, Tags.DefaultHidden).Select(t => t.TmdbId).ToList();

        // 1 kept; 10 kept (series are never "in theatres"); 2 Korean hidden;
        // 11 anime hidden; 3 in cinemas hidden.
        Assert.Equal(new[] { 1, 10 }, row);
    }

    [Theory]
    [InlineData("Jellyfin Roku", true)]
    [InlineData("Jellyfin Web", false)]
    [InlineData(null, false)]
    public void RecognisesTheRokuApp(string? client, bool roku)
    {
        Assert.Equal(roku, RokuClient.IsRoku(client));
    }

    [Fact]
    public void ReadsTheClientFromTheAuthHeader()
    {
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        context.Request.Headers["Authorization"] =
            "MediaBrowser Client=\"Jellyfin Roku\", Device=\"Roku TV\", DeviceId=\"x\", Version=\"3.2.5\", Token=\"t\"";
        var user = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity());
        Assert.Equal("Jellyfin Roku", RokuClient.ClientName(user, context.Request));
    }
}
