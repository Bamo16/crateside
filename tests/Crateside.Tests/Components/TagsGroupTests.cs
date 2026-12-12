using Crateside.Components;
using Crateside.Core.Familiarity;
using Crateside.Core.Genres;
using Crateside.Core.Ledger;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Tracks;
using Crateside.Tests.Tracks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Crateside.Tests.Components;

public sealed class TagsGroupTests : IDisposable
{
    private static readonly DateTimeOffset At = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly LedgerStore _ledger = new(LedgerStore.InMemory, TimeProvider.System);

    public TagsGroupTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        _ledger.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task Each_genre_is_a_tag_with_its_own_remove_and_a_removed_one_says_restore()
    {
        var record = new GenreRecord
        {
            Song = "song",
            Heard = ["hip hop", "pop"],
            LookedUpAt = At,
            Mine = ["Meme"],
            Rejected = ["Pop"],
        };

        var html = await RenderAsync<GenreStrip>(record, null);

        Assert.Contains("aria-label=\"Remove Hip Hop\"", html);
        Assert.Contains("aria-label=\"Remove Meme\"", html);
        Assert.Contains("aria-label=\"Restore Pop\"", html);
        Assert.Contains(">Restore</button>", html);
        Assert.Contains("role=\"combobox\"", html);
        Assert.Contains("aria-label=\"Add a genre\"", html);
        Assert.DoesNotContain(">Change", html);
        Assert.DoesNotContain(">Close", html);
        Assert.DoesNotContain("<details class=\"origin-fold", html);
    }

    [Fact]
    public async Task A_song_with_no_genre_says_why_in_full_with_the_add_input_under_it()
    {
        var record = new GenreRecord
        {
            Song = "song",
            Heard =
            [
                "films/games",
                "soundtrack",
                "video game music",
                "orchestral",
                "doujin",
                "vgm",
            ],
            LookedUpAt = At,
        };

        var html = await RenderAsync<GenreStrip>(record, null);

        Assert.Contains("No genre", html);
        Assert.Contains(
            "none of the 29 fits films/games, soundtrack, video game music, orchestral, doujin, vgm",
            html
        );
        Assert.Contains("styles: films/games, soundtrack, video game music, orchestral", html);
        Assert.Matches("<summary[^>]*>(\\+|&#x2B;)2 more</summary>", html);
        Assert.Contains("role=\"combobox\"", html);
    }

    [Fact]
    public async Task Familiarity_reads_low_to_high_with_the_numbers_value_marked_and_no_squares()
    {
        var record = new FamiliarityRecord
        {
            Song = "song",
            Listeners = 24_567,
            Pageviews = 0,
            LookedUpAt = At,
        };

        var html = await RenderAsync<FamiliarityStrip>(null, record);

        Assert.Matches("Obscure.*Niche.*Mainstream", html);
        Assert.Matches(
            "aria-pressed=\"true\"[^>]*><span class=\"segment-text\"[^>]*>Niche</span><span class=\"segment-mark\"[^>]*>numbers<",
            html
        );
        Assert.Contains("looked up", html);
        Assert.Contains("ListenBrainz listeners", html);
        Assert.Contains("counts", html);
        Assert.Contains("no article", html);
        Assert.DoesNotContain("class=\"square", html);
        Assert.DoesNotContain("By the numbers", html);
        Assert.DoesNotContain("Use the numbers", html);
    }

    [Fact]
    public async Task His_call_is_pressed_the_numbers_keep_their_mark_and_he_can_go_back_to_them()
    {
        var record = new FamiliarityRecord
        {
            Song = "song",
            Listeners = 24_567,
            Pageviews = 117_469,
            LookedUpAt = At,
            Settled = FamiliarityVocabulary.Niche,
            SettledOrigin = AnswerOrigin.Page,
        };

        var html = await RenderAsync<FamiliarityStrip>(null, record);

        Assert.Matches("aria-pressed=\"true\"[^>]*><span class=\"segment-text\"[^>]*>Niche<", html);
        Assert.Matches(
            "aria-pressed=\"false\"[^>]*><span class=\"segment-text\"[^>]*>Mainstream</span><span class=\"segment-mark\"[^>]*>numbers<",
            html
        );
        Assert.Contains("your call", html);
        Assert.Contains("Use the numbers", html);
    }

    [Fact]
    public async Task A_familiarity_removed_in_Live_presses_nothing_and_says_so()
    {
        var record = new FamiliarityRecord
        {
            Song = "song",
            Listeners = 24_567,
            Pageviews = 117_469,
            LookedUpAt = At,
            Rejected = [FamiliarityVocabulary.Mainstream],
        };

        var html = await RenderAsync<FamiliarityStrip>(null, record);

        Assert.Contains("No familiarity &#xB7; you removed it", html);
        Assert.DoesNotContain("aria-pressed=\"true\"", html);
        Assert.Matches(
            "<span class=\"segment-text\"[^>]*>Mainstream</span><span class=\"segment-mark\"[^>]*>numbers<",
            html
        );
    }

    private async Task<string> RenderAsync<TComponent>(
        GenreRecord? genre,
        FamiliarityRecord? familiarity
    )
        where TComponent : IComponent
    {
        var row = new TrackRow
        {
            TrackKey = "abcdefghijk",
            Title = "Artist - Song",
            Genre = genre,
            Familiarity = familiarity,
        };

        await using var services = new ServiceCollection()
            .AddSingleton(new GenreStore(_ledger))
            .AddSingleton(new FamiliarityStore(_ledger))
            .AddSingleton(new ActionLog(Path.Combine(_root, "actions.jsonl")))
            .AddSingleton(
                new TracksService(
                    new TracksReads(() => new TracksView { Rows = [row] }),
                    new StageHub()
                )
            )
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<TComponent>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { ["Row"] = row })
            );

            return output.ToHtmlString();
        });
    }
}
