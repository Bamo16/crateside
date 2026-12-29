using Crateside.Core.Ledger;
using Crateside.Core.MusicBrainz;

namespace Crateside.Tests.MusicBrainz;

public sealed class TrackYearTests : IDisposable
{
    private const string Upload = "https://www.youtube.com/watch?v=abcdefghijk";
    private const string Key = "abcdefghijk";

    private readonly string _root = Directory.CreateTempSubdirectory("crateside-years-").FullName;
    private readonly LedgerStore _ledger = new(LedgerStore.InMemory, TimeProvider.System);
    private readonly TrackYearStore _years;

    public TrackYearTests() => _years = new TrackYearStore(_ledger);

    public void Dispose()
    {
        _ledger.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void A_year_typed_after_the_download_wrote_one_is_the_users()
    {
        var file = Stem("one.flac", 1999);
        _years.Wrote([file]);

        var record = _years.Read()[Key];

        Assert.Null(record.Typed(1999));
        Assert.Equal(2004, record.Typed(2004));
    }

    [Fact]
    public void A_year_typed_where_the_download_wrote_none_is_the_users()
    {
        _years.Wrote([Stem("one.flac", 0)]);

        Assert.Equal(2004, _years.Read()[Key].Typed(2004));
    }

    [Fact]
    public void A_year_already_on_a_file_when_first_seen_is_not_shown_to_be_the_users()
    {
        Stem("one.flac", 1999);
        Stem("two.flac", 2001);
        _years.Saw([_root]);

        var record = _years.Read()[Key];

        Assert.Null(record.Typed(1999));
        Assert.Null(record.Typed(2001));
        Assert.Equal(2004, record.Typed(2004));
    }

    [Fact]
    public void A_year_appearing_where_an_older_track_had_none_is_not_taken_for_the_users()
    {
        Stem("one.flac", 0);
        _years.Saw([_root]);

        Assert.Null(_years.Read()[Key].Typed(2004));
    }

    [Fact]
    public void Seeing_a_track_again_adds_nothing_to_its_record()
    {
        var file = Stem("one.flac", 1999);
        _years.Saw([_root]);
        SetYear(file, 2004);
        _years.Saw([_root]);

        Assert.Equal(2004, new TrackYearStore(_ledger).Read()[Key].Typed(2004));
    }

    [Fact]
    public void A_later_download_adds_its_year_to_what_was_written()
    {
        _years.Wrote([Stem("one.flac", 1999)]);
        _years.Wrote([Stem("two.flac", 2001)]);

        Assert.Equal([1999, 2001], new TrackYearStore(_ledger).Read()[Key].Written.Order());
    }

    [Fact]
    public void The_users_year_replaces_the_earlier_years_the_source_and_musicbrainz_give()
    {
        var fill = new ReleaseFill(
            Key,
            ReleaseFillOutcome.Filled,
            DateTimeOffset.UnixEpoch,
            1,
            Year: 1975
        );

        Assert.Equal(
            new ReleaseYear(2004, false),
            ReleaseLine.YearOf(null, [1999, 2004], fill, [null, 2004])
        );
        Assert.Equal(["2004"], ReleaseLine.Describe(null, [1999, 2004], fill, [null, 2004]));
        Assert.Equal(new ReleaseYear(1975, true), ReleaseLine.YearOf(null, [1999], fill, [null]));
    }

    private string Stem(string name, uint year)
    {
        var path = Path.Combine(_root, name);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "silence.flac"), path);

        using var file = TagLib.File.Create(path);
        file.Tag.Comment = $"stemforge/0.4.0.0 | preset: Vocal - Full | source: {Upload}";
        file.Tag.Year = year;
        file.Save();

        return path;
    }

    private static void SetYear(string path, uint year)
    {
        using (var file = TagLib.File.Create(path))
        {
            file.Tag.Year = year;
            file.Save();
        }

        // The tag reader caches by size and time, which a quick rewrite can leave the same.
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
    }
}
