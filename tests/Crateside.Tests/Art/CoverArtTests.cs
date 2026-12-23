using Crateside.Core;
using Crateside.Core.Art;
using Crateside.Core.Ledger;
using Crateside.Core.MusicBrainz;

namespace Crateside.Tests.Art;

public sealed class CoverArtTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly CountingRunner _runner = new();
    private readonly List<IDisposable> _disposables = [];
    private readonly CoverArt _art;

    public CoverArtTests()
    {
        Assert.SkipUnless(FfmpegAudio.IsAvailable, "No ffmpeg on PATH.");
        Directory.CreateDirectory(_root);

        _art = new CoverArt(_runner, new CratesidePaths { ArtFolder = Path.Combine(_root, "art") });
    }

    public void Dispose()
    {
        foreach (var disposable in _disposables)
            disposable.Dispose();

        Directory.Delete(_root, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Audio(string name) => Path.Combine(_root, name);

    [Fact]
    public async Task The_small_cover_is_the_embedded_picture_cropped_square_and_the_full_one_is_untouched()
    {
        var file = Audio("a.flac");
        await FfmpegAudio.MakeAsync(file, 320, 180);

        var small = await _art.FindAsync("abc123", [file], CoverSize.Small, Ct);
        var full = await _art.FindAsync("abc123", [file], CoverSize.Full, Ct);

        Assert.Equal((160, 160), await FfmpegAudio.SizeOfAsync(small!.Path));
        Assert.Equal((320, 180), await FfmpegAudio.SizeOfAsync(full!.Path));
        Assert.Equal("image/jpeg", small.ContentType);
        Assert.NotEqual(small.ETag, full.ETag);
    }

    [Fact]
    public async Task A_kept_cover_is_served_without_running_ffmpeg_again()
    {
        var file = Audio("a.flac");
        await FfmpegAudio.MakeAsync(file, 200, 200);

        await _art.FindAsync("abc123", [file], CoverSize.Small, Ct);
        var runs = _runner.Runs;
        var again = await _art.FindAsync("abc123", [file], CoverSize.Full, Ct);

        Assert.NotNull(again);
        Assert.Equal(runs, _runner.Runs);
    }

    [Fact]
    public async Task A_cover_survives_the_file_moving_but_not_changing()
    {
        var file = Audio("a.flac");
        await FfmpegAudio.MakeAsync(file, 200, 200);
        var first = await _art.FindAsync("abc123", [file], CoverSize.Small, Ct);
        var runs = _runner.Runs;
        var moved = Audio("b.flac");
        File.Move(file, moved);

        var afterMove = await _art.FindAsync("abc123", [moved], CoverSize.Small, Ct);

        Assert.Equal(first!.ETag, afterMove!.ETag);
        Assert.Equal(runs, _runner.Runs);

        await FfmpegAudio.MakeAsync(moved, 400, 400, "blue");

        var afterChange = await _art.FindAsync("abc123", [moved], CoverSize.Full, Ct);

        Assert.Equal((400, 400), await FfmpegAudio.SizeOfAsync(afterChange!.Path));
    }

    [Fact]
    public async Task A_forgotten_cover_is_taken_again_from_the_audio_now_in_use()
    {
        var file = Audio("a.flac");
        await FfmpegAudio.MakeAsync(file, 200, 200);
        await _art.FindAsync("abc123", [file], CoverSize.Small, Ct);
        var runs = _runner.Runs;

        _art.Forget("abc123");
        var again = await _art.FindAsync("abc123", [file], CoverSize.Small, Ct);

        Assert.NotNull(again);
        Assert.True(_runner.Runs > runs);
    }

    [Fact]
    public async Task A_file_with_no_picture_has_no_cover_and_is_not_probed_again()
    {
        var file = Audio("plain.flac");
        await FfmpegAudio.MakeAsync(file);

        Assert.Null(await _art.FindAsync("abc123", [file], CoverSize.Small, Ct));

        var runs = _runner.Runs;

        Assert.Null(await _art.FindAsync("abc123", [file], CoverSize.Small, Ct));
        Assert.Equal(runs, _runner.Runs);
    }

    [Fact]
    public async Task A_file_without_a_picture_is_passed_over_for_the_next_that_has_one()
    {
        var plain = Audio("plain.flac");
        var covered = Audio("covered.flac");
        await FfmpegAudio.MakeAsync(plain);
        await FfmpegAudio.MakeAsync(covered, 300, 300);

        var cover = await _art.FindAsync("abc123", [plain, covered], CoverSize.Full, Ct);

        Assert.Equal((300, 300), await FfmpegAudio.SizeOfAsync(cover!.Path));
    }

    [Fact]
    public async Task A_track_that_gains_a_file_with_a_picture_gets_its_cover_after_having_none()
    {
        var plain = Audio("plain.flac");
        var covered = Audio("covered.flac");
        await FfmpegAudio.MakeAsync(plain);
        await FfmpegAudio.MakeAsync(covered, 300, 300);

        Assert.Null(await _art.FindAsync("abc123", [plain], CoverSize.Small, Ct));
        Assert.NotNull(await _art.FindAsync("abc123", [plain, covered], CoverSize.Small, Ct));
    }

    [Fact]
    public async Task Video_IDs_that_differ_only_in_case_keep_separate_covers()
    {
        var red = Audio("red.flac");
        var blue = Audio("blue.flac");
        await FfmpegAudio.MakeAsync(red, 100, 100, "red");
        await FfmpegAudio.MakeAsync(blue, 300, 300, "blue");

        await _art.FindAsync("AbC", [red], CoverSize.Full, Ct);
        var lower = await _art.FindAsync("abc", [blue], CoverSize.Full, Ct);
        var upper = await _art.FindAsync("AbC", [red], CoverSize.Full, Ct);

        Assert.Equal((300, 300), await FfmpegAudio.SizeOfAsync(lower!.Path));
        Assert.Equal((100, 100), await FfmpegAudio.SizeOfAsync(upper!.Path));
    }

    [Fact]
    public async Task A_youtube_track_with_an_embedded_cover_keeps_it_over_the_fill()
    {
        var (art, fills, covers) = WithFills();
        var embedded = Audio("embedded.flac");
        await FfmpegAudio.MakeAsync(embedded, 544, 544);
        await FfmpegAudio.MakePictureAsync(Path.Combine(covers, "abc123.mb.jpg"), 500, 500, "blue");
        fills.Record(Filled("abc123", "abc123.mb.jpg"));

        var cover = await art.FindAsync("abc123", [embedded], CoverSize.Full, Ct);

        Assert.Equal((544, 544), await FfmpegAudio.SizeOfAsync(cover!.Path));
    }

    [Fact]
    public async Task A_youtube_track_with_no_embedded_cover_gets_the_fill()
    {
        var (art, fills, covers) = WithFills();
        var plain = Audio("plain-yt.flac");
        await FfmpegAudio.MakeAsync(plain);
        await FfmpegAudio.MakePictureAsync(Path.Combine(covers, "abc123.mb.jpg"), 500, 500, "blue");
        fills.Record(Filled("abc123", "abc123.mb.jpg"));

        var cover = await art.FindAsync("abc123", [plain], CoverSize.Full, Ct);

        Assert.Equal((500, 500), await FfmpegAudio.SizeOfAsync(cover!.Path));
    }

    [Fact]
    public async Task An_import_with_its_own_picture_serves_its_own_over_the_fill()
    {
        var (art, fills, covers) = WithFills();
        var tagged = Audio("tagged.flac");
        await FfmpegAudio.MakeAsync(tagged, 320, 320);
        await FfmpegAudio.MakePictureAsync(Path.Combine(covers, "file~1.mb.jpg"), 500, 500, "blue");
        fills.Record(Filled("file~1", "file~1.mb.jpg"));

        var cover = await art.FindAsync("file~1", [tagged], CoverSize.Full, Ct);

        Assert.Equal((320, 320), await FfmpegAudio.SizeOfAsync(cover!.Path));
    }

    [Fact]
    public async Task An_import_with_no_picture_of_its_own_gets_the_fill()
    {
        var (art, fills, covers) = WithFills();
        var plain = Audio("plain.flac");
        await FfmpegAudio.MakeAsync(plain);
        await FfmpegAudio.MakePictureAsync(Path.Combine(covers, "file~2.mb.jpg"), 500, 500, "blue");
        fills.Record(Filled("file~2", "file~2.mb.jpg"));

        var cover = await art.FindAsync("file~2", [plain], CoverSize.Full, Ct);

        Assert.Equal((500, 500), await FfmpegAudio.SizeOfAsync(cover!.Path));
    }

    [Fact]
    public async Task A_kept_fill_gives_way_when_the_audio_gains_a_square_picture()
    {
        var (art, fills, covers) = WithFills();
        var file = Audio("later.flac");
        await FfmpegAudio.MakeAsync(file);
        await FfmpegAudio.MakePictureAsync(Path.Combine(covers, "abc123.mb.jpg"), 500, 500, "blue");
        fills.Record(Filled("abc123", "abc123.mb.jpg"));

        var first = await art.FindAsync("abc123", [file], CoverSize.Full, Ct);
        Assert.Equal((500, 500), await FfmpegAudio.SizeOfAsync(first!.Path));

        await FfmpegAudio.MakeAsync(file, 544, 544);

        var second = await art.FindAsync("abc123", [file], CoverSize.Full, Ct);
        Assert.Equal((544, 544), await FfmpegAudio.SizeOfAsync(second!.Path));
    }

    [Fact]
    public async Task A_kept_fill_from_before_the_audio_was_checked_is_checked_once_and_then_kept()
    {
        var (art, fills, covers) = WithFills();
        var embedded = Audio("old.flac");
        await FfmpegAudio.MakeAsync(embedded, 544, 544);
        await FfmpegAudio.MakePictureAsync(Path.Combine(covers, "abc123.mb.jpg"), 500, 500, "blue");
        fills.Record(Filled("abc123", "abc123.mb.jpg"));

        // The state before the embedded cover won: the fill's stamp, and no record of the audio.
        var fill = new FileInfo(Path.Combine(covers, "abc123.mb.jpg"));
        var kept = Path.Combine(_root, "art2");
        Directory.CreateDirectory(kept);
        File.Copy(fill.FullName, Path.Combine(kept, "abc123.full"));
        File.Copy(fill.FullName, Path.Combine(kept, "abc123.small.jpg"));
        File.WriteAllText(
            Path.Combine(kept, "abc123.stamp"),
            $"art:{fill.Length}:{fill.LastWriteTimeUtc.Ticks}"
        );

        var cover = await art.FindAsync("abc123", [embedded], CoverSize.Full, Ct);
        Assert.Equal((544, 544), await FfmpegAudio.SizeOfAsync(cover!.Path));

        var runs = _runner.Runs;
        await art.FindAsync("abc123", [embedded], CoverSize.Full, Ct);
        Assert.Equal(runs, _runner.Runs);
    }

    [Fact]
    public async Task A_kept_fill_over_audio_with_no_picture_is_not_probed_on_each_request()
    {
        var (art, fills, covers) = WithFills();
        var plain = Audio("bare.flac");
        await FfmpegAudio.MakeAsync(plain);
        await FfmpegAudio.MakePictureAsync(Path.Combine(covers, "abc123.mb.jpg"), 500, 500, "blue");
        fills.Record(Filled("abc123", "abc123.mb.jpg"));

        await art.FindAsync("abc123", [plain], CoverSize.Full, Ct);
        var runs = _runner.Runs;
        await art.FindAsync("abc123", [plain], CoverSize.Small, Ct);

        Assert.Equal(runs, _runner.Runs);
    }

    [Fact]
    public async Task A_square_embedded_picture_is_kept_over_the_fill_within_the_tolerance()
    {
        var (art, fills, covers) = WithFills();
        var file = Audio("almost.flac");
        await FfmpegAudio.MakeAsync(file, 520, 480);
        await FfmpegAudio.MakePictureAsync(Path.Combine(covers, "abc123.mb.jpg"), 500, 500, "blue");
        fills.Record(Filled("abc123", "abc123.mb.jpg"));

        var cover = await art.FindAsync("abc123", [file], CoverSize.Full, Ct);

        Assert.Equal((520, 480), await FfmpegAudio.SizeOfAsync(cover!.Path));
    }

    [Fact]
    public async Task A_widescreen_thumbnail_gives_way_to_the_fill()
    {
        var (art, fills, covers) = WithFills();
        var thumbnail = Audio("thumb.flac");
        await FfmpegAudio.MakeAsync(thumbnail, 320, 180);
        await FfmpegAudio.MakePictureAsync(Path.Combine(covers, "abc123.mb.jpg"), 500, 500, "blue");
        fills.Record(Filled("abc123", "abc123.mb.jpg"));

        var cover = await art.FindAsync("abc123", [thumbnail], CoverSize.Full, Ct);

        Assert.Equal((500, 500), await FfmpegAudio.SizeOfAsync(cover!.Path));
    }

    [Fact]
    public async Task A_widescreen_thumbnail_still_shows_when_there_is_no_fill()
    {
        var thumbnail = Audio("thumb-only.flac");
        await FfmpegAudio.MakeAsync(thumbnail, 320, 180);

        var cover = await _art.FindAsync("abc123", [thumbnail], CoverSize.Full, Ct);
        Assert.Equal((320, 180), await FfmpegAudio.SizeOfAsync(cover!.Path));

        var runs = _runner.Runs;
        await _art.FindAsync("abc123", [thumbnail], CoverSize.Small, Ct);
        Assert.Equal(runs, _runner.Runs);
    }

    [Fact]
    public async Task A_track_with_no_picture_anywhere_gets_its_uploads_and_asks_once()
    {
        var (art, uploads) = WithUpload(true);
        var plain = Audio("plain.flac");
        await FfmpegAudio.MakeAsync(plain);

        var cover = await art.FindAsync("abc123", [plain], CoverSize.Full, Ct);
        await art.FindAsync("abc123", [plain], CoverSize.Small, Ct);

        Assert.Equal((544, 544), await FfmpegAudio.SizeOfAsync(cover!.Path));
        Assert.Equal(1, uploads.Asked);
    }

    [Fact]
    public async Task A_track_with_no_audio_on_disk_gets_its_uploads_picture()
    {
        var (art, _) = WithUpload(true);

        Assert.NotNull(await art.FindAsync("abc123", [], CoverSize.Small, Ct));
    }

    [Fact]
    public async Task An_embedded_picture_is_never_replaced_by_the_uploads()
    {
        var (art, uploads) = WithUpload(true);
        var file = Audio("wide.flac");
        await FfmpegAudio.MakeAsync(file, 320, 180);

        await art.FindAsync("abc123", [file], CoverSize.Small, Ct);

        Assert.Equal(0, uploads.Asked);
    }

    [Fact]
    public async Task A_none_stamp_from_before_the_uploads_picture_is_looked_at_again()
    {
        var (art, uploads) = WithUpload(true);
        var plain = Audio("plain.flac");
        await FfmpegAudio.MakeAsync(plain);
        var file = new FileInfo(plain);
        Directory.CreateDirectory(Path.Combine(_root, "art3"));
        File.WriteAllText(
            Path.Combine(_root, "art3", "abc123.stamp"),
            $"none:{file.Length}:{file.LastWriteTimeUtc.Ticks}"
        );

        Assert.NotNull(await art.FindAsync("abc123", [plain], CoverSize.Small, Ct));
        Assert.Equal(1, uploads.Asked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task An_upload_that_yields_nothing_is_not_asked_again_at_once(bool? answer)
    {
        var (art, uploads) = WithUpload(answer);

        Assert.Null(await art.FindAsync("abc123", [], CoverSize.Small, Ct));
        Assert.Null(await art.FindAsync("abc123", [], CoverSize.Small, Ct));
        Assert.Equal(1, uploads.Asked);
    }

    private (CoverArt Art, FakeUpload Uploads) WithUpload(bool? answer)
    {
        var uploads = new FakeUpload(answer);
        var art = new CoverArt(
            _runner,
            new CratesidePaths
            {
                ArtFolder = Path.Combine(_root, "art3"),
                CoversFolder = Path.Combine(_root, "covers3"),
            },
            uploads: uploads
        );
        _disposables.Add(art);

        return (art, uploads);
    }

    private sealed class FakeUpload(bool? answer) : IUploadPicture
    {
        public int Asked { get; private set; }

        public async Task<bool?> SaveAsync(string trackKey, string path, CancellationToken ct)
        {
            Asked++;

            if (answer is true)
            {
                await FfmpegAudio.MakePictureAsync($"{path}.jpg", 544, 544, "blue");
                File.Move($"{path}.jpg", path);
            }

            return answer;
        }
    }

    private (CoverArt Art, ReleaseFillStore Fills, string Covers) WithFills()
    {
        var covers = Path.Combine(_root, "covers");
        var ledger = new LedgerStore(LedgerStore.InMemory, TimeProvider.System);
        var fills = new ReleaseFillStore(ledger);

        Directory.CreateDirectory(covers);
        var art = new CoverArt(
            _runner,
            new CratesidePaths { ArtFolder = Path.Combine(_root, "art2"), CoversFolder = covers },
            fills
        );

        _disposables.AddRange([ledger, art]);

        return (art, fills, covers);
    }

    private static ReleaseFill Filled(string trackKey, string coverFile) =>
        new(trackKey, ReleaseFillOutcome.Filled, DateTimeOffset.UnixEpoch, 0, CoverFile: coverFile);

    [Fact]
    public async Task A_track_with_no_file_on_disk_has_no_cover()
    {
        Assert.Null(await _art.FindAsync("abc123", [Audio("gone.flac")], CoverSize.Small, Ct));
    }
}
