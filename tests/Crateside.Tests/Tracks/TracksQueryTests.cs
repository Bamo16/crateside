using Crateside.Core.Tracks;
using Microsoft.AspNetCore.WebUtilities;

namespace Crateside.Tests.Tracks;

/// <summary>The Tracks address round trip (#249).</summary>
public sealed class TracksQueryTests
{
    private static string Url(string search, TrackFilter filter) =>
        QueryHelpers.AddQueryString(
            "/tracks",
            TracksQuery
                .For(search, filter)
                .Where(pair => pair.Value is not null)
                .Select(pair => KeyValuePair.Create(pair.Key, (string?)pair.Value!.ToString()))
        );

    [Fact]
    public void A_search_and_chip_go_in_the_address_and_come_back()
    {
        var url = Url("Weebl & co", TrackFilter.All);
        var query = QueryHelpers.ParseQuery(url[url.IndexOf('?')..]);

        Assert.Equal("Weebl & co", query["q"]);
        Assert.True(Enum.TryParse<TrackFilter>(query["filter"], ignoreCase: true, out var filter));
        Assert.Equal(TrackFilter.All, filter);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_cleared_box_drops_q(string search) =>
        Assert.Null(TracksQuery.For(search, TrackFilter.Unfinished)["q"]);

    [Fact]
    public void Every_chip_survives_its_name() =>
        Assert.All(
            Enum.GetValues<TrackFilter>(),
            filter =>
            {
                Assert.True(
                    Enum.TryParse<TrackFilter>(
                        (string)TracksQuery.For("", filter)["filter"]!,
                        ignoreCase: true,
                        out var back
                    )
                );
                Assert.Equal(filter, back);
            }
        );
}
